# The wire protocol

Only Compze uses this protocol. It isn't public, and we don't design it for other implementations.

Compze's two transports, named pipes and TCP, use the same wire protocol, at version 9 (`ExchangeFraming.Version`). A
connection carries many calls at the same time. Each request has an exchange id. A client writes its next request as
soon as the previous frame has been written, and the server reads it even while earlier handlers run. The handler that
finishes first sends its response first. The classes that both transports use are in the namespace
`Compze.Tessaging._private.Transport.FramedConnections`.

## A connection

- **First, the client sends its preface and its introduction:** the four ASCII bytes `CPZE`, the version byte, the
  client instance id, and the connection number (`ExchangeFraming.ClientIntroduction`). The client instance id is a
  GUID, as 16 bytes in RFC 4122 byte order. The connection number is a little-endian uint64. It is never zero, and it is
  higher for each connection that the client instance opens.
- **Then the server accepts the connection:** it sends `CPZE`, its version byte, and its acceptance
  (`ExchangeFraming.Acceptance`). The acceptance contains the maximum number of outstanding requests, as a positive
  little-endian uint16, and the `Endpoints._private.EndpointInstance` that accepted the connection: the endpoint's id
  and the instance's id, each as 16 bytes in RFC 4122 byte order. This handshake completes before any request is sent.
  An invalid preface closes the connection, and nothing is executed.
- **The name of a named pipe** is `Compze.v9.` followed by a GUID. The version in the name comes from the same constant
  as the version byte.
- **The client instance id** identifies one instance of the transport client, across all its connections. A
  `Client.TypermediaClient`, which has no `Endpoints.EndpointId`, has a client instance id too. The id isn't used for
  authorization.

## Which instance a connection has reached

**An address doesn't identify the process that listens there.** When an endpoint no longer listens at a TCP port, the
operating system can give the port to another process. On Linux, this can happen immediately. A sender that still has the
old address would then send its requests to the wrong endpoint, which would execute them if it handles their types. An
exactly-once tessage would be recorded as received, and never reach its receiver.

**So the sender checks which instance it has reached, before it sends anything.** Each request has a
`Transport.RequestDestination`: an address, and the `EndpointInstance` that the request is meant for. The client compares
this instance with the one in the acceptance. If they differ, it doesn't send the request.

- **The request then fails as if nothing listened at the address,** with
  `PeerExchangeFailedException.IsPeerUnreachable`. The caller's code for an unreachable endpoint handles this: the outbox
  sends the tessages again later, and a typermedia call waits for the endpoint's next process. The message of the
  exception names both instances.
- **`PeerExchangeFailedException.IsInstanceMismatch` is true too.** It makes discovery query the address again. See [when
  another process has an endpoint's address](how-endpoints-are-discovered.md#when-another-process-has-an-endpoints-address).
- **Discovery's own query is meant for any instance** (`RequestDestination.ForAnyInstanceAt`), because it asks which
  endpoint listens at the address. All other requests are meant for the instance that responded to this query, also the
  probe of a paused best-effort stream and the requests about subscription notifications.
- **The check is made for each request, and not for each connection,** because discovery uses the same connection as the
  other requests to the address.
- **The instances are compared, and not only the endpoint ids.** Two processes can run endpoints with the same id, such
  as an endpoint and its next process. Only discovery decides that a process is an endpoint's next process.

## A frame

| Field, in wire order | Encoding | Meaning |
|---|---|---|
| Remaining frame length | uint32 LE | The number of bytes after this field. The header, the extensions and the payload are checked against this length before they are used. |
| Frame kind | byte | 1 request, 2 response, 3 cancellation, 4 stop notice. |
| Code | byte | The kind of a request (`Transport.TransportRequestKind`), the outcome in a response (`Transport.TransportOutcome`), or 0 in a cancellation or a stop notice. |
| Exchange id | uint64 LE | Unique within this connection, and not zero. The client assigns the ids in the order in which it writes the requests. Responses and cancellations contain the id of the request. A stop notice doesn't belong to an exchange, and has 0. |
| Extension length, then the extension bytes | uint16 LE, then that many bytes | In a typermedia request: eight little-endian bytes, the signed number of milliseconds that remain until the call's deadline. In all other frames, the extensions are empty. |
| Payload | The rest of the frame | In a request, the tessage with its id and type. In a response, the data of the outcome. Empty in a cancellation or a stop notice. |

An exchange id belongs to one attempt to send a request. A new connection starts a new sequence of ids. When a
connection has used its last id, it waits for the outstanding responses, and then ends. The ids never start again from
the beginning.

- **A request with exactly-once tessages, kind 1:** after the empty extensions come the sender's endpoint id, as a
  length-prefixed UTF-8 string, and the number of tessages, an int32 of at least 1. Then, for each tessage: its id, the
  id and the name of its type, and its body, each as a length-prefixed UTF-8 string, and then its sequence number and
  the sequence number of its declared predecessor, each as an int64. The tessages are consecutive in the sender's
  delivery stream to the receiver, and in its order. The inbox admits all of them in one transaction, or none. Kind 2
  isn't used.
- **A request with a best-effort tevent, kind 7,** has two more length-prefixed UTF-8 strings after its body: the
  publishing endpoint's id, and the id of its instance, a version-7 GUID (`_private.EndpointInstance`). A subscriber
  uses the instance id to determine the order of a publisher's instances. See [best-effort delivery across a publisher's
  instances](best-effort-delivery-across-a-publishers-instances.md).
- **A response with outcome 5, rejected before execution, or 6, outcome unknown,** contains the type of the failure and
  its details, each as a length-prefixed UTF-8 string.
- **A response with outcome 2, handler failed,** contains the same two strings, and then the message of the exception
  that the handler threw, as a length-prefixed UTF-8 string.
- **A response with outcome 7, rejected because a predecessor is missing,** contains the same two strings, and then the
  sequence number of the last tessage that the receiver's inbox admitted from the sender, as an int64.

## When a machine vanishes

A machine can be paused, or lose its power or its network. Then nothing closes its TCP connections. So both ends of each
connection use TCP keepalive (`Transport.VanishedMachineDetection`). After 5 seconds without any data, the connection is
probed every second. After 5 probes without a response, it ends. So a call that has been sent fails after about ten
seconds, with an unknown outcome. Connecting to a machine that doesn't respond ends after 5 seconds. The call then
wasn't executed. This was tested between two machines on 2026-12-02 and 2026-12-03.

## The deadline

A request contains the number of milliseconds that remain until the call's deadline when the request is sent. The number
is rounded up, and is zero when the deadline has passed (`RemoteCallBudget.MillisecondsRemaining`). The request never
contains the time of the deadline, because the clocks of the two machines can differ.

- **The sender calculates the number when it writes the frame** (`ExchangeFraming.EncodedFrame`), after any wait for
  capacity and for the writer. It also sets the exchange id at that moment.
- **The receiver calculates its own deadline** when it has read the whole frame
  (`RemoteCallBudget.FromRemainingMilliseconds`). A frame with a negative number is invalid. If the deadline would be
  later than the last time that .NET can represent, it is that time.
- **Within a machine, the deadline is one point in time.** A handler sees the deadline of its own machine
  (`IRemoteTypermediaCall.Deadline`). A call that the handler makes with this deadline contains the time that is then
  left. So waits for a route, retries and calls made by the handler all share the same limit.
- **The receiver doesn't count the time that the request needed to arrive,** so its deadline is later than the caller's
  by that time. Because the number is rounded up, it is never earlier. The caller enforces its own deadline.

## The client

The client (`FramedConnections.FramedConnectionEndpointTransportClient`) has one duplex connection for each address,
which it opens when it first sends a request there. Each connection (`FramedConnections.ClientConnection`) has its own
reader thread and its own writer thread, and neither runs the continuations of callers. The reader first opens the
connection, for at most 10 seconds. All callers wait for the same opening. A caller that cancels its call doesn't cancel
the opening for the others.

1. **The request is queued.** It is serialized and added to the connection's queue. The caller's cancellation and
   deadline apply while it waits there. A request that is cancelled, or whose deadline expires, in the queue is removed
   from it, so it was certainly never sent. So is a request that is meant for another instance than the one that the
   connection has reached: immediately, or if the connection is still being opened, when the acceptance arrives.
2. **The writer claims the request,** as soon as the number of requests in flight is below the maximum. In one short
   update under a lock, it removes the first request from the queue, assigns its id, and registers it as in flight. This
   happens before the first byte is written. From then on, the request may be executed, and a caller that cancels can't
   withdraw it. A cancelled call never leaves a partial frame in front of another caller's frame.
3. **The reader matches the response to the request.** It validates the complete response, and completes the request
   that has its id. A request completes only once: with its response, or because the caller abandons it. If the reader
   has already accepted a response, a later cancellation has no effect. When a caller abandons a request, it immediately
   gets a `Typermedia.RemoteCallCanceledException`, or the exception for an expired deadline. The request still counts
   as in flight until its response arrives or the connection ends. The late response is discarded.
4. **A cancellation is sent for an abandoned typermedia request** that the writer had claimed. There is at most one for
   each request. It is written after the frame of the request, before all requests in the queue, and doesn't count
   toward the maximum. It gets no response of its own: the request still gets exactly one response, as long as the
   connection lives. No cancellation is sent for an abandoned delivery or discovery query.

When the reader or the writer fails, the connection ends, once:

- **A request in flight** fails with an unknown outcome. The transport never sends it again.
- **A request that was still in the queue** certainly wasn't sent. All of these are sent over one new connection, each
  with its original deadline. If this connection can't be opened, they fail as not executed. They also fail as not
  executed, without a new connection, if a new one couldn't help, such as when no server listens at the address, or when
  the endpoint uses another protocol version (`ClientConnection.CanReconnect`).
- **A request that had completed** retains its outcome.
- **Whatever the old connection still reads or closes** affects only its own requests.

## The receiver, its capacity and its stop

The server's reader (`FramedConnections.ServerConnection`) reads complete frames in the order in which they arrive. For
each request, it registers the id, starts the execution on the thread pool, and immediately reads the next frame. So no
handler runs on the reader, not even a synchronous one. When an execution finishes, its complete response is written.
One response is written at a time, in the order in which the executions finish.

- **At most 64 requests can be outstanding for each client instance** (`ExchangeFraming.Window`). This limit includes
  all kinds of requests, and can't be configured. The client uses the smaller of its own limit and the one that the
  server sent. So when the limit is reached, a client that follows the protocol makes its next request wait, and the
  reader can always still read cancellations. A duplicate request id, an unsupported frame, a request above the limit,
  or a response with an unknown id ends the connection. A late cancellation of a request that has finished has no
  effect.
- **The running requests of a client instance are counted across its connections** (`FramedConnections.ServerPeer`).
  When a connection ends, its requests that haven't started are dropped, and its running typermedia calls are cancelled.
  Another connection of the same client instance can start to read as soon as the old one's reader has ended. It doesn't
  wait for the old one's handlers, but they count toward the limit until they have actually returned. So a caller that
  repeatedly times out and reconnects can't accumulate handlers that ignore cancellation. The server removes this state
  when the client instance has no connection any more, and its last execution has ended.
- **A cancellation** applies only to the request with its id on the same connection. It cancels the request's token,
  outside the reader and its lock. A request that hasn't started is rejected with
  `TransportOutcome.RejectedBeforeExecution`. A handler that is running can finish, stop because of the cancellation, or
  ignore it, and the response states only what the receiver can prove. When a connection ends, all typermedia calls that
  are outstanding on it are cancelled. This doesn't affect exactly-once tessages that the inbox is storing, or
  best-effort tevents that have been admitted.
- **When the endpoint stops,** it stops admitting requests before it retracts its address. It rejects new requests, and
  those that haven't started, with `TransportOutcome.StoppingBeforeExecution`. It uses the same outcome for a slow tuery
  that it cancels in a handover, although the tuery's handler may have run in part. It writes one stop notice on each
  connection. If a connection is accepted later, it writes the notice immediately after the acceptance. After the
  notice, the client writes only cancellations, and closes the connection when every request that it has written has its
  response. The server's reader continues until then. The stop waits for the admitted executions, and then for up to
  five seconds for the clients to close their connections. A forced stop closes every connection immediately. See [how
  an endpoint stops serving its callers](how-an-endpoint-stops-serving-its-callers.md).

## Connection numbers: which connection of a client instance is served

With TCP, one end of a connection can still be open when the other end is closed, for example when the server's machine
was paused or disconnected, and never received the client's close. A client can also abandon a connection while it opens
it, and open another one. So the order in which connections arrive doesn't show the server which one is newer. Only the
client knows that. So the server stores, for each client instance, the highest connection number that it has received
(`ServerPeer.TrySupersedeWith`).

- **A connection with a higher number replaces the previous one.** The server closes the previous connection while its
  reader still runs. That reader then ends in the same way as when its client has disconnected, and releases the reader
  slot when it has left its read loop. Only then does the new connection get the slot. So two readers never admit
  requests for one client instance at the same time, and everything that the old connection admitted comes before
  anything that arrives on the new one. The limit on running requests, and the wait of a best-effort tevent for the
  previous one (`ServerPeer._bestEffortExecuting`), aren't affected.
- **A connection whose number isn't higher is an old one that arrived late.** The server closes it without accepting it.
  The current connection and the reader slot aren't affected.
- **If a connection is replaced while it still waits for the slot,** it gets the slot in its turn, can't write its
  acceptance because its stream is closed, and releases the slot to the next one.
- **The server removes a client instance, and its highest number,** when the last connection of the client instance has
  ended and its last execution has ended. If an old connection arrives after that, the server serves it as a first
  connection. The client's next connection then replaces it.
- **The numbers require that a client instance has only one connection to a server.** This is the case, because an
  endpoint has only one address.

The order of exactly-once tessages never depends on the connection that carries them. The inbox admits a tessage only if
its high-water mark for the sender equals the predecessor that the tessage declares. It acknowledges a tessage at or
below the mark as a duplicate. So if a tessage was admitted on a connection that was then replaced, and its
acknowledgement was lost, the new connection sends it again, and it is acknowledged as a duplicate. A tessage whose
frame was only partly received was never admitted.

## Why delivery order holds on a shared connection

| Traffic | What ensures its order |
|---|---|
| Exactly-once tevents and tommands | One `TessagingConnection.ExactlyOnceDeliveryStream` for each pair of sender and receiver sends only the undelivered tessages with the lowest sequence numbers. It continues only when the receiver has acknowledged that it has stored them, and `Outbox.ITessageStorage.MarkAsReceivedAsync` has completed. Other exchanges may finish meanwhile, but none of them can acknowledge these tessages. |
| Exactly-once tessages that were rejected, or whose response is outstanding | They stay in the outbox. After a new connection has been opened, the same receiver gets them with the same ids and sequence numbers. The predecessor is read from the outbox again. The inbox compares them with its high-water mark, and admits them or acknowledges duplicates. When the sender cancels a request, this never counts as a failed handling attempt, never marks an inbox row as failed, and never unblocks the queue. |
| Best-effort tevents | One `TessagingConnection.BestEffortDeliveryStream` removes one tevent at a time from the queue, sends it, and awaits its response. If the connection to the same receiver instance is replaced, the next best-effort tevent from this client instance waits until the previous one, which was already admitted, has been handled. |
| Typermedia calls and discovery queries | Independent calls can run and finish at the same time. A caller that needs an order awaits the first call before it makes the second one. A tommand that was certainly rejected can be sent to the endpoint's next process. A tommand whose outcome is unknown can't be sent again, because its exchange id doesn't show whether it was executed. |

The outbox and the inbox ensure the order of durable delivery. So a higher limit on outstanding requests can't start the
next durable delivery while the sender awaits the current acknowledgement.

## Finding a named pipe

A server publishes its address only after it has created its listening pipe. A client checks whether the pipe exists
before it waits for a connection to it (`NamedPipeAddress.Exists`).

- **On Windows,** the client looks for the exact name in the directory of local named pipes. This opens no connection,
  and also finds a pipe that is busy. If the pipe doesn't exist, the client fails immediately. If it exists, the client
  waits for the connection.
- **On Unix,** .NET implements a named pipe as a socket in the file system. A relative pipe name is a file in the
  temporary directory, with the prefix `CoreFxPipe_`. If the file doesn't exist, there is no server at the address. But
  the file can remain after a process has crashed, so its existence proves nothing. The client then tries to connect,
  within the normal time limit. A failure while it connects or during the handshake proves that no request was sent.

## When to change the wire version

During alpha, all processes that call each other are upgraded together. So any change to what they send each other
increases the version, for all transports together. Nothing is optional. No code handles what another version sends,
except to recognize it and report the difference.

## How peers report protocol version mismatches

Every later version must continue to report a different version in the way described here. If a version changed it,
earlier versions couldn't distinguish it from a peer that isn't there.

- **If a client finds that an endpoint uses another version,** the exchange fails immediately with a
  `Typermedia.ProtocolVersionMismatchException`, and the client opens no new connection
  (`ClientConnection.CanReconnect`). The caller gets a `Typermedia.TessageNotExecutedException` with this exception as
  its cause, because nothing was executed. The message contains both versions, and says which process to upgrade: the
  one that uses the older version.
- **With named pipes, the name shows the version.** A pipe is named `Compze.v<version>.` followed by a unique part. A
  client reads the version from the name, and doesn't connect to a pipe of another version
  (`NamedPipeAddress.FindServerProtocolVersion`). The first version named its pipes `Compze.` followed by 32 hexadecimal
  digits, which is read as version 1.
- **On a connection, over TCP or a named pipe, the preface shows the version.** The client sends its preface first. The
  endpoint responds with its own preface, also to a client that uses another version
  (`ExchangeFraming.RejectIncompatibleClientAsync`), and the client reads the endpoint's version from this response
  (`ExchangeFraming.ReadPeerProtocolVersion`).
  - The endpoint reads while it responds, and until the client closes the connection, but for at most two seconds. A
    client sends its complete introduction before it reads, and the endpoint doesn't know the length of the introduction
    in another version. If the endpoint responded without reading, it could wait for a client that waits for it. If it
    closed the connection while some of the client's bytes were unread, a TCP connection would be reset, and the
    response could be lost.
  - The endpoint logs a warning with both versions, the address at which it listens, and which process to upgrade.
- **An endpoint, or a `Client.TypermediaClient`, that finds such a peer in its registry** doesn't connect to it, and
  tries again every second. An endpoint logs a warning that contains the versions, and logs again only when the failure
  changes. A client logs it at debug level. If a call then waits for a typermedia handler until its handler-availability
  timeout expires, the message of its exception contains the peer's address, both versions, and which process to
  upgrade. Where the `Typermedia.ProtocolVersionMismatchException` itself is found depends on what the caller knows:
  - **It has discovered no handler:** in `NoHandlerForTypermediaTypeException.FailedConnections`, by address.
  - **It has discovered a handler, and the peer now listens at the same address:** as the `InnerException` of the
    `Typermedia.HandlerUnavailableException`.
  - **It has discovered a handler, and the peer listens at another address,** which is always the case with named pipes:
    only in the message, because nothing shows that the peer is that endpoint's next process.
- **An exception:** a version 2 endpoint closes a TCP connection without a response. No TCP transport of version 2 was
  released.
