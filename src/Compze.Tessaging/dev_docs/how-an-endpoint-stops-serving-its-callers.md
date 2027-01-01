# How an endpoint stops serving its callers

An endpoint can stop while others call it, for example when a new process replaces its process.

- **The guarantee:** when an endpoint stops normally, each caller learns either the result of its call, or that the call
  certainly wasn't executed. A call that wasn't executed is sent again, to the endpoint's next process: see [waiting
  sends](peers.md#waiting-sends). So posting a tommand never fails because of the moment during a stop at which it is
  posted.
- **The exception:** in a handover, a slow tuery is cancelled, and its caller sends it to the successor. See [slow
  tueries in a handover](#slow-tueries-in-a-handover).
- **How this is ensured:** the server never closes a connection on which there may be unread data. It notifies the
  client that it is stopping, and the client closes the connection.

| Concept | In the code |
|---|---|
| The server: accepting connections, and ending them when it stops | [FramedConnections/FramedConnectionServer.cs](../_private/Transport/FramedConnections/FramedConnectionServer.cs) |
| The server's end of one connection | [FramedConnections/ServerConnection.cs](../_private/Transport/FramedConnections/ServerConnection.cs) |
| The client's end of one connection | [FramedConnections/ClientConnection.cs](../_private/Transport/FramedConnections/ClientConnection.cs) |
| The stop notice in the wire protocol | [The wire protocol](the-wire-protocol.md#a-frame) |

## The steps

1. **The stop first closes the server's admission** (`TransportRequestHandlerMap.CloseRemoteAdmission`). A request that
   hasn't been admitted by then isn't executed. Each connection then writes a stop notice. A connection that is accepted
   later writes it immediately after the acceptance.
2. **The client reads the stop notice.** From then on, it sends no more requests on the connection. The requests that
   wait in its queue, and all new ones, end as rejected by a stopping endpoint (`ClientConnection.TryEnqueue`). The
   client still sends cancellations for calls that are in flight. Otherwise, the stop would wait for work that nobody
   needs.
3. **The server continues to read and to respond.** It finishes the requests that it had admitted, except [slow tueries
   in a handover](#slow-tueries-in-a-handover), and sends their responses. It reads the requests that were on their way,
   and rejects them.
4. **The client closes the connection** when it has the response to each of its requests. If it has none in flight, it
   closes the connection immediately.
5. **When all admitted requests have been executed, the server stops listening.** It ends the connections that it hasn't
   accepted, and waits for the clients to close the others, for at most five seconds
   (`FramedConnectionServer.ClientCloseTimeout`) on the `TimeProvider` registered in the container. Then it closes the
   connections that are still open, and logs a warning.

## The reasons

- **Why the client closes the connection.** Only the client knows when it has read every response. If the server closed
  the connection first, responses could be lost. When a TCP connection is closed while the server's end has unread data,
  the operating system resets it, and the client's operating system can discard data that the client hasn't read yet.
  Then a tommand that was sent at that moment is never read, and the response to one that had been executed can be lost.
  In both cases, the caller gets a `Typermedia.TessageOutcomeUnknownException`.
- **Why the server sends the notice first, and not last.** In HTTP/2, the server's last frame says which request it
  processed last. Then the client can still send something that the server never reads, and both sides must determine
  what that was. With our notice, everything that is sent is read, and no request must be counted. This also holds if
  the process is killed during a long stop: a client that has read the notice has nothing on its way that it sent after
  reading it.
- **Why the client opens no new connection to the address until this one is closed.** A client instance has only one
  connection to a server at a time. If the client opened another one, the server would close the older one, on which
  calls are still running. See [connection
  numbers](the-wire-protocol.md#connection-numbers-which-connection-of-a-client-instance-is-served).
- **Why the stop doesn't cancel the write that accepts a connection.** The client sends requests as soon as it has
  received the acceptance. If the write were cancelled after its bytes had been sent, no stop notice would follow. So
  the stop either prevents the acceptance, or waits for the client to close the connection, as for all other
  connections.
- **Why the server stops listening before it waits.** Discovery queries a stopping process again every second, on a new
  connection. These connections could extend the wait to the whole five seconds.

## Slow tueries in a handover

If a successor is expected, the stop cancels the tueries from other endpoints and clients that are still running one
second after it began (`Endpoint.EngineLifecycleAdapter.HandOverSlowTueriesAsync`). It responds with
`TransportOutcome.StoppingBeforeExecution`, as to a call that arrives after the stop began. So the caller waits for the
successor, and sends the tuery to it. Magnus decided this on 2027-01-01. Before that, one slow tuery could delay a
handover by up to 30 seconds.

**When a successor is expected:** from the call of `EndpointAddressAnnouncement.ExpectSuccessor`, unless the address has
already been retracted. The same call makes the registry mark the handover, so the two always agree. It has two callers:

- `IEndpoint.HandOverToSuccessorAsync`, also if a stop without a successor has already begun
- an endpoint that declares `ExactlyOnceEndpointBuilder.EnableProcessHandover`, when another process requests it. If the
  application itself stops the endpoint after that, a successor is still expected.

**The reasons:**

- **Why only tueries.** They only read, so the successor can execute them from the start. All tommands finish.
- **Why not the tueries that the endpoint sends to itself.** `TypermediaLoopback` never sends a call again. They finish.
- **Why only after one second.** Most tueries take milliseconds, and return their result.
- **Why the second doesn't wait for the address to be retracted.** The stop first waits for the work that the
  application declared with `ExactlyOnceEndpointBuilder.OnHandoverRequested`. That work can wait for the slow tuery
  itself, and then only the cancellation ends both.
- **Why the result of a handler that finishes despite the cancellation is returned.** The caller still waits for the
  response, and the successor doesn't have to execute the tuery again. After the other reasons to cancel a call, nobody
  waits any longer, so its result is discarded (`RemoteCallLifetime.ThrowIfResultIsDiscarded`).
- **Why every exception that the handler throws after the cancellation counts as cancelled.** A handler can wrap the
  cancellation in an exception of its own. If the failure is real, the successor's handler fails too. The exception is
  logged as information.
- **Why a forced stop that comes later changes nothing.** The first reason to cancel a call applies
  (`RemoteCallLifetime.End`). The forced stop closes the connection, so the caller sends the tuery once more.

**A handler that ignores its token** blocks the stop until it has finished, or until the stop is forced after 30
seconds.

**The tueries that can fail because of this,** although they would get their result in a stop without a successor:

- No successor comes in time.
- The call's deadline is too short for the wait and for a second execution.
- The caller is stopping too, so it doesn't wait for a successor.
- The stop waits for the tuery's caller. For example, the endpoint executes a tommand whose handler calls another
  endpoint, and that endpoint sends a tuery back. The stop is then forced after 30 seconds.

## When a caller still doesn't know whether a call was executed

- The process crashes or is killed while it may be executing the call, or while the call is on its way.
- The stop is forced. This happens immediately if the token of the stop is cancelled or the endpoint has a fatal
  failure, and otherwise if work is still running after 30 seconds. The server then closes every connection.
- The client hangs, or the network fails, for longer than the five seconds.

## Why delivery stays exactly-once and in order

**The guarantee depends on three things, which a stop doesn't change:** the sequence number that the sender's outbox
gives each tessage before it is first sent, the high-water mark in the receiver's inbox, and the fact that each pair of
sender and receiver has only one delivery stream at a time, which sends one batch at a time. See [how the outbox numbers
each pair's tessages](how-the-outbox-numbers-each-pairs-tessages.md).

**The stop notice never determines whether a tessage has been delivered.** For the delivery stream, a stopping receiver
is only another failed attempt. The batch stays in the outbox. It is sent again with the same sequence numbers, and its
predecessor is read from the outbox again. Only an acknowledgement marks the batch as received, and only the inbox
acknowledges it, after it has admitted the batch. So the guarantee holds even if a notice is lost, or if a request that
ended as rejected had actually been admitted: the inbox would acknowledge the batch as a duplicate when it arrives
again.

This table shows what happens to a batch, depending on where it is when the receiver's process stops or crashes:

| The batch is | The receiver stops normally | The receiver's process crashes |
|---|---|---|
| in the client's queue, not sent | It ends as rejected, and is sent to the next process. | The same. It was certainly never sent. |
| on its way, not read | It is read and rejected, and is sent to the next process. | The connection is lost. The batch is sent again, and the inbox admits it for the first time. |
| read and rejected, and the rejection is on its way | The sender gets the rejection. | The connection is lost, with the same result as above. |
| being admitted, not committed | The stop waits for the admission, and the sender gets the acknowledgement. | The transaction rolls back, including the high-water mark, with the same result as above. |
| admitted, and the acknowledgement is on its way | The sender gets it, and marks the batch as received. | The connection is lost. The batch is sent again, is at or below the high-water mark, and is acknowledged as a duplicate. |
| acknowledged, and the sender hasn't marked it | The sender marks it. | The same, because marking it doesn't involve the receiver. |

- **A forced stop, and a connection that the client hasn't closed after the five seconds,** have the same effect as a
  crash at that moment.
- **If the sender's process crashes** at any of these moments, its next process loads the batch from the outbox and
  sends it again, unless it was marked as received. The inbox admits it, or acknowledges it as a duplicate.
- **What the receiver has admitted and not handled** is handled after the transport has stopped, or by the next process,
  from the inbox. Neither depends on the connections.
- **The order is preserved.** No batch can overtake another, because the stream sends the next one only when this one
  has been acknowledged. The receiver's next process gets its own connection and stream, which starts only when the old
  stream has ended: see [how endpoints are
  discovered](how-endpoints-are-discovered.md#2-and-3-the-order-in-which-a-connection-is-installed). Until then, the old
  stream continues to retry, and each attempt fails: on the same connection, where the client rejects the batch because
  the server is stopping, on a new connection, which gets a stop notice, or without a connection.
- **If another endpoint takes over the receiver's handlers,** nothing changes, because a batch is bound to its receiver,
  and is sent only to that endpoint.

So an acknowledgement can be lost only in a crash, a forced stop or a network failure, or if the sender hangs. A normal
stop never loses one.

## Best-effort tevents

If a stopping subscriber rejects a best-effort tevent, the tevent is dropped, because best-effort tevents are never sent
again. The order is preserved, because only one is in flight at a time.

## Where it is specified

- **The server's behavior in the wire protocol:**
  `FramedConnections.When_an_endpoint_stops_while_a_client_is_connected`.
- **The client's behavior in the wire protocol:** the facts in
  `Typermedia/When_a_remote_endpoint_serves_concurrent_calls.TheStopNotice.cs`.
- **A call, or its response, that is on its way at the last moment,** for endpoints and clients:
  `UnavailableEndpoints.When_a_call_or_its_reply_is_on_its_way_as_the_endpoint_finishes_its_stop`.
- **An exactly-once delivery, or its acknowledgement, at the last moment:**
  `ExactlyOnce.When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way`.
- **Slow tueries in a handover:** `UnavailableEndpoints.When_an_endpoint_hands_over_while_it_executes_a_tuery`,
  `UnavailableEndpoints.When_an_endpoint_whose_registry_blocks_its_start_stops_and_is_then_told_to_hand_over` and
  `ProcessHandover.Given_a_running_instance_of_an_endpoint_that_hands_over_and_is_executing_a_peers_slow_tuery`.
- **Slow tueries in other stops:**
  `UnavailableEndpoints.When_an_endpoint_stops_without_a_successor_while_it_executes_a_tuery`.
- **Callers that post without a pause while the endpoint is replaced,** over named pipes and TCP:
  `Typermedia.When_an_endpoint_is_replaced_again_and_again_while_tommands_are_posted_without_a_pause`.
