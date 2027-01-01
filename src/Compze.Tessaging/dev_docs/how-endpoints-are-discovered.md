# How endpoints are discovered

An endpoint, or a `Client.TypermediaClient`, has a registry that lists addresses. Discovery queries the process at each
address to find out which endpoint it runs, and updates the connections as processes start, stop and are replaced.

| Concept | In the code |
|---|---|
| Discovery: the loop, the queries, and which responses are used | [Routing/EndpointDiscovery.cs](../_private/Routing/EndpointDiscovery.cs) |
| What discovery calls when it has found an endpoint | [Routing/IDiscoveredEndpoints.cs](../_private/Routing/IDiscoveredEndpoints.cs) |
| Connections, and the routes of tueries and typermedia tommands, for endpoints and clients | [Routing/TypermediaRouter.cs](../_private/Routing/TypermediaRouter.cs) |
| An endpoint's router, which adds delivery | [Routing/TessagingRouter.cs](../_private/Routing/TessagingRouter.cs) |
| A client's router | [_private/TypermediaClientRouter.cs](../Typermedia/Client/_private/TypermediaClientRouter.cs) |

- **The guarantee:** the advertisement of an endpoint's later process is never replaced by that of an earlier one, and
  there is at most one connection to an endpoint at a time. Exactly-once, in-order delivery depends on both. See [why
  delivery stays exactly-once and in order](#why-delivery-stays-exactly-once-and-in-order).
- **A process that hangs delays no other.** Each query has its own thread and a timeout. So a process that accepts the
  connection and never responds doesn't prevent an endpoint from starting, or from discovering other endpoints.

## One loop, and a thread for each query

- **One loop reads the registry.** Only this loop drops and installs connections, one at a time, and it awaits each of
  them. So however many queries are pending, no two connections are ever installed or dropped at the same time.
- **Each query has its own thread,** so the loop never waits for a process. The thread only gets the response, and
  doesn't use it.
- **A query fails if the process doesn't respond within 15 seconds,** on the `TimeProvider` registered in the container.
  It also fails if the response isn't valid. Both are failures of the process at that address, and affect no other.
- **A response is valid or invalid as a whole.** It is invalid if a part is missing, if a type id can't be read, or if
  it advertises a type that no route can serve (`EndpointDiscovery.Query.AssertRoutable`). This is checked before the
  response is used, so no part of an invalid response is ever recorded. If a response without its
  `EndpointInformation.HandledTessageTypes` were treated as one from an endpoint that handles nothing, all undelivered
  tessages to that endpoint would be stranded permanently.
- **A failure while a valid response is used,** such as while the advertisement is stored, is this endpoint's own
  failure, and is fatal.
- **The loop wakes** when the registry signals a change, when a query has completed, and at the latest after one second.
  The one-second interval is for what no signal reports: a process that has crashed, and an address that must be tried
  again.
- **An application's own registry may throw when the token of its wait is cancelled,** which happens each time a query
  completes. An `OperationCanceledException` then only wakes the loop. Any other exception means that the registry
  [can't be read](#what-differs-between-an-endpoint-and-a-client).

Each time the loop wakes, it makes a pass:

1. It reads the registry.
2. It drops the connections to addresses that are no longer registered.
3. It uses the responses that have arrived, in the order in which the queries were started. It ignores a response from
   an address that is no longer registered. If the process that responded is already connected, its connection stays as
   it is.
4. It queries each registered address that has no connection, whose last query failed, or whose connection requires it.
   A connection requires it when calls over it are suspended or closed, or when another instance than the connected one
   has been found there (`EndpointConnection.RequestRediscovery`).

**A process that is listed at two addresses is connected at one of them,** as long as it can be reached there. A
registry can list a process twice, for example by the name of its machine and by its IP address. The other address has
no connection, so it is queried in each pass. If a call or a delivery couldn't reach the process at the connected
address (`EndpointConnection.HasFailedToReachProcess`), and the process responds at the other address, it is connected
there instead, in the same way as any other process.

**At most one query is pending for each address.** An address isn't queried again until the loop has woken for another
reason than a completed query. Otherwise, an address whose connection fails immediately would be queried again and again
without a pause.

### What a start waits for

- **An endpoint's start** completes when each address that was listed when it began has been tried: its response has
  been used, its query has failed, or the address has left the registry. So a process that hangs delays a start by at
  most 15 seconds. No later pass waits for a query.
- **A client's `TypermediaClient.Build`** returns immediately, and the client's first calls wait. The
  handler-availability timeout of a call starts only when each address that was listed when the client was built has
  been tried. So a timeout of zero means: call the endpoint if it is available, and otherwise fail immediately.
- **A call is sent as soon as one connected endpoint handles it.** So if two endpoints handle a type, this is detected
  only when both are connected. Only then is a `Client.MultipleHandlersForTypermediaTypeException` thrown.

### What differs between an endpoint and a client

- **What connecting means.** An endpoint records the advertisement, and starts the streams that deliver. A client only
  registers what the endpoint handles, and its address.
- **A registry that can't be read** is a fatal failure of an endpoint, which stops. The application that hosts it can
  start it again. A client has no such host. So it continues with the endpoints that it knows, and reads the registry
  again (`_private.RetryingEndpointRegistry`). If a call finds no handler meanwhile, its exception has the registry's
  failure as the `InnerException`.

### Threads

- **The loop waits on its own thread** (`ThreadingBX.DedicatedThread`). It waits almost all the time, and would
  otherwise block one of the few threads of the thread pool for each endpoint in the process.
- **In a client, the whole pass runs on that thread,** because nothing in it awaits a task that hasn't completed. So a
  synchronous call can find its endpoint even while every thread-pool thread is busy.
- **In an endpoint, the pass continues on the thread pool when it has to wait.** This is the case when an exactly-once
  endpoint stores an advertisement in its database, and when a dropped connection's send loops must end. The loop awaits
  this, and doesn't block its own thread. If it blocked, the ambient transaction could be left open, and its connection
  would hold its locks until the transaction times out.
- **The loop's thread lives as long as discovery runs.** When a thread ends, Windows cancels the I/O that the thread
  started, such as a database command that the pass still awaits.

## Why delivery stays exactly-once and in order

### What delivery requires of discovery

A receiver's advertisement determines which tessages are stored for it, and which are stranded. When a new advertisement
lacks a type that the previous one had, the undelivered tessages of that type are stranded permanently: see [the
advertisement lifecycle](peers.md#the-advertisement-lifecycle). And the order of the tessages to a receiver requires
that only one stream at a time sends them, and that this stream loads its backlog after it has registered with the
outbox's numbering: see [how the outbox numbers each pair's tessages](how-the-outbox-numbers-each-pairs-tessages.md). So
discovery must ensure three things:

1. **The advertisement of an earlier process is never recorded after that of a later one.** Otherwise, tessages that
   only the later process handles would be stranded, although that process runs and handles them.
2. **An advertisement is recorded before the connection is installed.** Otherwise, the new stream would load and deliver
   tessages that the recording is about to strand.
3. **The old stream to a receiver has ended before the new one starts.**

### 1. An earlier process's advertisement is never recorded after a later one's

**The rule: a response is used only if its query was started after the last use of a response from the same endpoint.**
If not, the address is queried again immediately.

The proof: the processes of an exactly-once endpoint respond to discovery one after another, never two at the same time,
because a process listens only while it holds the endpoint's process lock. Assume that the response used last came from
process P, and that the next response from the same endpoint that the rule permits comes from process Q.

- P responded before its response was used.
- The query to Q was started after that use, and Q responded after its query was started.
- So Q responded after P did. Therefore, Q is either P itself or a later process. ∎

The queries are numbered, and the rule compares these numbers, so no clock is involved. Only the loop starts queries and
uses responses. So "started after that use" means that the number is higher than the last one that had been assigned
when the response was used.

**Why it isn't enough to use the responses in the order of their queries:** a query can wait at an address before
anything listens there, for example with a registry of fixed addresses. The endpoint's next process can then respond to
a query that was started before the query to which its old process responded. In the order of the queries, the old
process's advertisement would then be recorded last, and tessages would be stranded.
`ExactlyOnce.When_a_receivers_old_process_answers_discovery_after_its_next_process_has` specifies both orders.

- **The query numbers are retained for as long as discovery runs,** also for an endpoint that has no connection any
  more. The response of its old process can arrive after its next process has started and stopped.
- **An advertisement never changes while a process runs,** so it doesn't matter how long after the response it is
  recorded.
- **A response from an address that has left the registry isn't used.** The registry is read after the response has
  arrived. So there is no connection to a process that had retracted its address by then.
- **The proof doesn't apply to a best-effort endpoint,** because it has no process lock, and an old and a new process of
  it can run at the same time. Nothing is stored for it that could be stranded. The registry determines which of the two
  its peers connect to: see [when two instances of an endpoint discover each
  other](when-two-instances-of-an-endpoint-discover-each-other.md).
- **The proof depends on the process lock.** A process that loses its lock while it runs stops itself. Until it has
  stopped, both this process and the next one can respond. See [the process lock](storage.md#the-process-lock).

### 2. and 3. The order in which a connection is installed

`TessagingRouter.ConnectAsync` performs these steps. The loop awaits all of them before it does anything else:

1. **`TessagingConnection.ReportInstallationStarted`** counts the installation as work in flight, for the testing host.
2. **`IPeerRegistry.RecordAdvertisementAsync`** strands the tessages of the types that the new advertisement lacks,
   stores the advertisement, puts it into effect in memory, and decides what to do with the tevents that are held for
   the peer.
3. **`TessagingRouter.DropConnectionAsync`** drops the connection to the process that was at the address, and any other
   connection to the same endpoint. It waits until their send loops have ended.
4. **`TessagingRouter.TryInstall`** publishes the routes and starts the new streams, in one update under the router's
   monitor.

So a stream starts only after the advertisement has been recorded, and after the endpoint's old stream has ended. **The
connection to replace is looked up when the response is used,** not when the query was started, because other responses
may have installed and dropped connections meanwhile.

**The previous advertisement stays in effect until the response is used.** It determines what is stored for the peer, as
it also does between a process's start and its discovery. The recording then strands what the new process doesn't
handle.

### When another endpoint takes over a handler

A pass reads the registry, then drops the connections to unregistered addresses, and then uses the responses. So when a
new endpoint has replaced one that is gone, the old one's route is removed before the new one's is added.

The two can also be connected at the same time, because the old endpoint still runs. Discovering several connected
endpoints that handle the same type causes no failure. A send of that type waits until only one of them is connected,
for at most the handler-availability timeout. Then it throws an exception that names them. This applies to every kind of
tessage with a single handler, except a call that is addressed to one of the endpoints.

### Calls that couldn't reach a process

When a call can't reach a process, its connection is suspended for calls until the process has responded again. **Only
the response to a query that was started after the suspension resumes it,** because an earlier response doesn't show
whether the process can still be reached. This applies only to tueries and typermedia tommands. The delivery streams
continue when calls are suspended.

### When another process has an endpoint's address

An address can lead to another process than before, for example because the operating system has given the TCP port of a
crashed endpoint to another one. The registry may list the address the whole time, so discovery can't notice this by
itself. The next request to the connected instance does: it isn't sent, and fails as if the process couldn't be reached.
See [which instance a connection has reached](the-wire-protocol.md#which-instance-a-connection-has-reached).

**The failure makes the next pass query the address again.** Exactly-once deliveries, best-effort deliveries, probes and
requests about subscription notifications call `EndpointConnection.OnRequestFailed`, which requests this. Typermedia
calls suspend the connection for calls, which has the same effect. What happens then depends on which endpoint responds:

- **Another endpoint:** the connection to the previous one is dropped, and the other endpoint is connected. What is
  stored or queued for the previous endpoint stays there, and is delivered when it is discovered at another address.
- **Another instance of the same endpoint:** it is the endpoint's next process, and replaces the previous one as always.
  Until discovery has identified it, it gets nothing.

Without this, the endpoint's next process would get no exactly-once tessages if it listened at the same address as the
previous one.

### Crashes, stops and hanging processes during discovery

- **A crash before the advertisement has been stored:** either nothing has changed, or the tessages of the types that
  the new advertisement lacks have been stranded. After its next start, the endpoint queries again, and records the
  advertisement again.
- **A crash after the advertisement has been stored, and before the new stream starts:** after the next start, the
  connection loads the backlog.
- **A stop during a pass:** the stop cancels the pending queries. It waits for the pass, including any recording in it,
  and for the threads of the queries. No part of discovery still runs when the endpoint releases its process lock.
- **A process that responds, and ends before its response is used:** if its address is still registered, a connection to
  it is installed, as if it had ended just afterwards. Deliveries to it fail and are retried until its next process is
  discovered.
- **A process that hangs:** its query fails after 15 seconds, and is started again. Meanwhile, all other connections are
  kept up to date. The tessages that are stored for the endpoint wait.

## Where it is specified

- **Late responses:** `ExactlyOnce.When_a_receivers_old_process_answers_discovery_after_its_next_process_has`, and
  `UnavailableEndpoints.When_an_endpoint_answers_discovery_only_once_it_is_registered_no_more`.
- **Processes that hang, the 15 seconds, and a start that waits for every address:**
  `UnavailableEndpoints.When_a_registered_process_hangs`.
- **A process that is listed at two addresses:** `ExactlyOnce.When_a_receiver_is_listed_at_two_addresses`,
  `UnavailableEndpoints.When_an_endpoint_is_listed_at_two_addresses`, and
  `When_best_effort_delivery_is_interrupted.delivery_goes_on_at_the_subscribers_other_address_once_it_cannot_be_reached_where_it_is_connected`.
- **Another process at an endpoint's address:** `ExactlyOnce.When_another_process_gets_a_receivers_address`,
  `BestEffort.When_another_process_gets_a_subscribers_address`, and
  `UnavailableEndpoints.When_a_call_cannot_reach_the_endpoint_it_goes_to.because_another_endpoint_has_its_address`. The
  next process of a receiver at the same address:
  `ExactlyOnce.When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way`.
- **Invalid responses:** `UnavailableEndpoints.When_a_registered_process_gives_an_invalid_answer`, and
  `ExactlyOnce.When_a_receivers_answer_to_discovery_lacks_what_the_receiver_handles`.
- **An application's own registry:** `Typermedia.Given_an_applications_registry_that_throws_when_its_wait_is_cancelled`.
- **Calls that wait, from an endpoint and from a client:** the facts with `PCTForEachCallerAttribute` in
  `test/Compze.Tessaging.Specifications/Typermedia/UnavailableEndpoints`.
- **Suspended calls:** `Routing.Given_a_connection_whose_calls_are_suspended`, in
  Compze.Tessaging.InternalSpecifications.
- **A client's registry:** `Typermedia.Given_a_pure_client_whose_registry_cannot_be_read`, and the specifications of a
  registry that lists no endpoint, or an address where nothing listens.
- **Calls while every thread-pool thread is busy:**
  `WithExhaustedThreadPool.The_navigator_of_a_typermedia_client_calling_another_process`.
