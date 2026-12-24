# How an endpoint stops serving its callers

An endpoint's process stops, as when its next one is to replace it, while others call it. Built 2026-12-24, from the topic
[Design: a stopping endpoint tells its callers, so that no tommand is lost in a restart](cloyt:topic?id=6034d0f39ab8401ebadf14d34a55f776).

- **The guarantee:** when an endpoint stops normally, its callers learn of every call either its result or that it certainly wasn't executed. A call
  that wasn't is sent again, to the endpoint's next process ([waiting sends](peers.md#waiting-sends--implicit-per-call-a-timeout)). So posting a
  tommand never fails because of when it's posted during a stop.
- **How:** the server never closes a connection that may hold something unread. It tells the client that it is stopping, and the client closes the
  connection.

| Concept | In the code |
|---|---|
| The server: accepting connections, and ending them as it stops | [FramedConnectionServer](../_private/Transport/FramedConnections/FramedConnectionServer.cs) |
| The server's end of one connection | [ServerConnection](../_private/Transport/FramedConnections/ServerConnection.cs) |
| The client's end of one connection | [ClientConnection](../_private/Transport/FramedConnections/ClientConnection.cs) |
| The stop notice on the wire | [the wire protocol](the-wire-protocol.md#a-frame) |

## The steps

1. **The stop closes the server's admission** (`TransportRequestHandlerMap.CloseRemoteAdmission`), first of all it does. Nothing that hasn't been
   admitted by then is executed. That has every connection write a stop notice, in turn with the replies. One that is accepted later writes it as soon
   as it has been accepted.
2. **The client reads the stop notice.** From then on it sends no more requests on the connection. Those that wait in its queue end as rejected by a
   stopping endpoint, and so does each new one (`ClientConnection.TryEnqueue`). It still sends the cancellation of a call that is in flight, since the
   stop would otherwise wait for work that nobody wants.
3. **The server goes on reading and replying.** What it had admitted is finished, and answered. What was on its way is read, and rejected.
4. **The client closes the connection** once no request of its is without a reply. A client that has none in flight does so at once.
5. **When all that was admitted has been executed, the server stops listening.** It ends the connections that it hasn't accepted, and waits for the
   clients to close the others: for five seconds at most (`FramedConnectionServer.ClientCloseTimeout`), measured on the container's clock. It closes
   those that are open after that, and logs a warning.

## Why it's done so

- **Why the client closes the connection.** Only the client knows when it has read every reply. A server that closes first can lose replies too: when
  a TCP connection is closed while it holds something unread, the system resets it, and the client's system can discard what the client hasn't read
  yet. Until 2026-12-24 the server closed first. A tommand that was sent just then was never read, and one that had been executed could lose its
  reply. Either way the caller got a `TessageOutcomeUnknownException`.
- **Why the server says it first, not last.** With a last word that says which request it read last, as HTTP/2 has, something would still be sent and
  never read, and each side would have to work out what. Now nothing goes unread, and no request needs to be counted. It holds also when the process
  is killed during a long stop: whoever has read the notice has nothing on its way but what was sent before it.
- **Why the connection stays the one to its address until it's closed.** If the client opened another one meanwhile, the server would close the older
  one under the calls that are still running, since a client instance has one connection at a time
  ([connection numbers](the-wire-protocol.md#connection-numbers-which-connection-of-a-client-instance-is-served)).
- **Why the stop doesn't cancel the write that accepts a connection.** The client sends requests as soon as it has the acceptance. If the write were
  cancelled when its bytes had already gone, no stop notice would follow it. So the stop either prevents the acceptance, or waits for the client to
  close the connection as for any other.
- **Why the server stops listening before it waits.** Discovery asks a stopping process again every second, over a new connection. Those could keep
  the wait going for all five seconds.

## When a caller still doesn't know whether a call was executed

- The process crashes or is killed while it may be executing the call, or while the call is on its way.
- The stop is forced: at once, by a cancelled token or a fatal failure, or when what it executes hasn't ended after 30 seconds. The server then closes
  every connection.
- The client hangs, or the network fails, for longer than the five seconds.

## Exactly-once, in-order delivery, walked through

**What the guarantee rests on, none of which has changed:** the number that the sender's outbox gives each tessage before it's first posted, the
high-water mark in the receiver's inbox, and that each sender and receiver pair has one delivery stream at a time, which posts one batch at a time
([how the outbox numbers each pair's tessages](how-the-outbox-numbers-each-pairs-tessages.md)).

**The stop notice decides nothing about delivery.** For the delivery stream, "the receiver is stopping" is one more failed attempt: the batch stays in
the outbox, and is posted again with the same numbers and the predecessor read from the rows again. Only an acknowledgement marks it as received, and
only the inbox writes one, once it has admitted the batch. So the guarantee holds even if a notice is lost, or if a request that ended as rejected had
been admitted after all: the inbox would acknowledge it as a copy when it comes again.

What can happen to a batch, by the moment at which the receiver's process stops or crashes:

| The batch is | The receiver stops normally | The receiver's process crashes then |
|---|---|---|
| in the client's queue, not sent | It ends as rejected, and goes to the next process. | The same: it was certainly never sent. |
| on its way, not read | It is read and rejected, and goes to the next process. | The connection is lost. It is posted again, and the inbox admits it for the first time. |
| read and rejected, and the rejection is on its way | The sender gets the rejection. | The connection is lost. As above. |
| being admitted, not committed | The stop waits for the admission, and the sender gets the acknowledgement. | The transaction rolls back, the mark with it. As above. |
| admitted, and the acknowledgement is on its way | The sender gets it, and marks the batch as received. | The connection is lost. The batch is posted again, lies at or below the mark, and is acknowledged as a copy. |
| acknowledged, and the sender hasn't marked it | The sender marks it. | The same: marking needs only the sender. |

- **A client that hasn't closed its connection after the five seconds,** and a forced stop, are as a crash at that moment.
- **If the sender's process crashes** at any of these moments, its next process loads the batch from the outbox and posts it again, unless it was
  marked. The inbox admits it, or acknowledges it as a copy.
- **What the receiver admitted and hasn't handled** is drained once the transport has stopped, or handled by the next process, from the inbox. Neither
  depends on the connections.
- **The order holds.** No batch overtakes another, since the stream posts the next one only once this one is acknowledged. The receiver's next process
  gets a connection and a stream of its own, which starts only when the old one has ended
  ([how endpoints are discovered](how-endpoints-are-discovered.md#2-and-3-the-order-of-an-installation)). Until then the old stream goes on trying:
  over the same connection, whose client answers for the stopping server, over a new one, which gets a stop notice, or in vain.
- **When another endpoint takes over what the receiver handled,** nothing changes: a batch is bound to its receiver, and goes only to that.

An acknowledgement now gets lost only in a crash, a forced stop, a network failure or when the sender hangs. A normal stop could lose it before.

## Best-effort tevents

A subscriber's rejection drops the tevent, as before, since nothing on this tier is ever sent again. The order holds: one is in flight at a time.

## Where it's specified

- **The server's side, on the wire:** `FramedConnections.When_an_endpoint_stops_while_a_client_is_connected`.
- **The client's side, on the wire:** the facts in `Typermedia/When_a_remote_endpoint_serves_concurrent_calls.TheStopNotice.cs`.
- **A call, or its reply, that is on its way at the last moment,** for endpoints and clients:
  `UnavailableEndpoints.When_a_call_or_its_reply_is_on_its_way_as_the_endpoint_finishes_its_stop`.
- **An exactly-once delivery, or its acknowledgement, at the last moment:**
  `ExactlyOnce.When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way`.
- **Callers that post without a pause while the endpoint is replaced:**
  `Typermedia.When_an_endpoint_is_replaced_again_and_again_while_tommands_are_posted_without_a_pause`. It fails on the code before this, over named
  pipes and TCP.
