# Peers: what an endpoint knows about the endpoints it works with

This document explains what an endpoint stores about other endpoints, and what it uses this for: which endpoints get a
tevent, which endpoint a tommand is bound to, queueing for endpoints that are down, and waiting for handlers. Read
[Tessaging](tessaging.md) first. [The tevent delivery model](tevent-delivery-model.md) explains the delivery guarantees.
The website describes the same behavior for users, in [Delivery
guarantees](https://compze.net/docs/tessaging/delivery-guarantees.html) and [Readiness and waiting
sends](https://compze.net/docs/tessaging/readiness-and-waiting-sends.html).

## The concepts

- **A peer** is another endpoint, as seen from this one. It is identified by its `Endpoints.EndpointId`, and has a
  lifecycle: it is discovered, and its advertisement can change. An endpoint can declare that it requires a peer
  (`EndpointBuilder.RequirePeers`). An endpoint is never its own peer, because its own handler map handles its tessages.
- **An advertisement** lists all remotable tessage types that an endpoint handles or subscribes to, for both the
  TessageBus and Typermedia.
- **`Peers.KnownPeer`** contains a peer's identity and its last known advertisement.
- **`_internal.IPeerRegistry`** stores the known peers, and finds the peers that handle or subscribe to a type.
- **`Discovery.IEndpointRegistry`** is something else: it lists the addresses at which endpoints can currently be
  discovered.

The principle behind the design is: **don't lose information unless this can't be avoided. A lower guarantee must be
declared, and is never the default.** Endpoints that communicate without exactly-once guarantees still depend on each
other, and know each other. If tevents for a peer may be lost whenever it is disconnected, declare this for that peer,
with `EndpointBuilder.DoNotQueueTeventsFor`.

## Known peers

- **Discovery records them.** When the router connects to a process of a peer, it first records the peer's advertisement
  (`IPeerRegistry.RecordAdvertisementAsync`). The first time, this creates the known peer. Each later time, it replaces
  the whole stored advertisement. The router registers routes only after that. So every connection belongs to a known
  peer.
- **They are held in memory, and loaded at the start.** `IPeerRegistry.Peers`, `IPeerRegistry.GetSubscriberIds` and
  `IPeerRegistry.GetHandlerIds` read from memory. The stored peers are loaded in the endpoint's listening phase.
- **The kind of endpoint determines how long they are stored.** An exactly-once endpoint stores them in its own tables
  in the domain database (`_private.DurablePeerRegistry`), so they survive restarts of both endpoints. A best-effort
  endpoint has them only in memory, until its process ends (`_private.ProcessLifetimePeerRegistry`). It can declare the
  peers that it needs after a restart with `EndpointBuilder.RequirePeers`.
- **A known peer may not have been discovered since this start.** A peer that is loaded from the database is known by
  the advertisement that an earlier process recorded. It counts as discovered when its advertisement has been recorded
  since this endpoint started. `_private.KnownPeerMap` stores which peers have been.
- **A peer that is gone stays known.** A crash, a stop, and an address that is removed from the registry affect only
  connections, and when tessages are delivered. None of them removes a known peer.

## How known peers affect delivery

### Exactly-once tevents: the receivers are the known subscribers

The receivers of an exactly-once tevent are all known peers whose stored advertisement subscribes to it
(`IPeerRegistry.GetSubscriberIds`). A subscription matches if the type of the published wrapper is assignable to it.
Whether a peer is connected at that moment makes no difference. The outbox stores the receivers together with the
tevent, in the publishing transaction. When a peer connects again, its connection loads the peer's undelivered tessages
from the outbox. So a subscriber that was down when the tevent was published, such as during a normal restart, gets it
when it returns.

**For a required peer that hasn't been discovered** since this start (`EndpointBuilder.RequirePeers`), the outbox also
*holds* every other exactly-once tevent. It stores and marks them. When the peer has been discovered, its advertisement
determines which of them it gets, and the rest are deleted. So a peer that is deployed for the first time, or that
returns with more subscriptions than before, gets what has been published since the publisher started. See [holding
exactly-once tevents for required peers](holding-exactly-once-tevents-for-required-peers.md).

### Exactly-once tommands: bound to one receiver when they are sent

When an exactly-once tommand is sent, it is bound to one receiver: the only connected endpoint that handles its type or,
if none is connected, the only known peer that handles it (`IPeerRegistry.GetHandlerIds`). All tessages between a sender
and a receiver go through the one ordered delivery stream of this pair, and the receiver deduplicates them. **This
structure ensures exactly-once, in-order delivery.** It has these consequences:

- **A known handler that is down gets the tommand when it returns.** The send doesn't fail because the handler is down.
- **A bound tommand is never moved to another endpoint's stream.** If an endpoint is replaced by one with a new
  `Endpoints.EndpointId`, the undelivered tommands wait for the endpoint that they are bound to, and new ones are bound
  to the new endpoint when it is connected. If a receiver never returns, its tommands wait until someone decides
  explicitly what happens to them: see [removing known peers](#removing-known-peers-not-implemented). Tessaging never
  delivers them to another endpoint on an assumption.
  - *Rejected: choosing the receiver at each delivery attempt.* This was built, and removed on the same day
    (2026-07-16), because it breaks exactly-once delivery when an endpoint is replaced. A receiver deduplicates only
    what it has received itself. If an endpoint had admitted a tommand, and its acknowledgement was lost, the tommand
    could be delivered to the new endpoint and be handled a second time.
- **If several connected endpoints handle the type, the send waits** until only one of them is connected. Discovering
  them causes no failure.
- **If several known peers handle the type and none is connected, the send waits too.** This happens when an endpoint
  has been replaced, and the old one is still known. As soon as exactly one of them is connected, the tommand can be
  bound to it. In both cases, if the timeout expires first, the send throws a
  `Dispatching.MultipleHandlersForTessageTypeException`, which names the peers. If several of them are connected, the
  solution is to stop the one that should no longer handle the type. If none of them is connected, the solution is to
  start the current handler. The exception type is internal on purpose: it reports a problem in the deployment that must
  be fixed, and that callers shouldn't catch.
- **A tommand that the sending endpoint itself handles isn't bound to a peer.** Its handler runs immediately, within the
  sender's unit of work or, if it is deferred, through the endpoint's own inbox.

### Best-effort tevents: queued while a peer is disconnected

The publisher has a queue in memory for each known subscriber (`BestEffortDelivery.BestEffortTeventQueues`). The queue
isn't tied to a connection. Tevents that are published while the peer is down are queued in the order of their commits,
and delivered when it returns. When a delivery fails, the tevent that was in flight is dropped, with a logged warning,
and the stream pauses. The tevents behind it stay in the queue, in order. Delivery resumes when the peer responds to a
probe, which is a discovery query and contains no tevent, or when it connects again. If another process has got the
peer's address, delivery doesn't resume, because the probe is meant only for the connected instance, and isn't sent to
another. So the publisher loses a queued tevent only if it was in flight when a delivery failed, or if the publisher's
process ends.

- **At most 10,000 tevents are queued for a peer.** A publish that would exceed this throws an
  `Exceptions.BestEffortTeventQueueOverflowException`, which names the peer and the limit. The publisher must then slow
  down or handle the failure, and no tevent is lost silently. The place in the queue is reserved within the publisher's
  transaction, and released if it rolls back.
- **`EndpointBuilder.RequirePeers` queues from the start.** All tevents published before the peer has been discovered
  are held in order, up to the same limit. When it is discovered, those that it subscribes to are delivered, and the
  rest are dropped. So the order in which the endpoints start doesn't matter.
- **`EndpointBuilder.DoNotQueueTeventsFor` turns queueing off for one peer.** It applies to the relationship with that
  peer, not to the whole endpoint. The peer gets tevents only while it is connected. If a delivery to it fails, its
  whole queue is dropped. This applies only to best-effort tevents. So an exactly-once endpoint can declare the same
  peer with `EndpointBuilder.RequirePeers` too: then only exactly-once tevents are held for it, and there is no
  best-effort queue that waits for the discovery. If a best-effort endpoint declares a peer with both, building the
  endpoint fails (`BestEffort.BestEffortEndpointBuilder`), because requiring the peer would have no effect.
- **Tueries and typermedia tommands are never queued.** Their callers wait for a result, so they have a timeout instead:
  see [waiting sends](#waiting-sends).

## The advertisement lifecycle

- **First discovery.** The peer is recorded. It gets nothing that was published before this, except what was held for it
  because it is required. Nothing can be bound to a peer before it is known. So if the outbox already has rows that are
  bound to the peer when it is discovered for the first time, an assertion fails (`Outbox.PeerLifecycleObserver`).
  Tevents that are held for the peer aren't bound to it.
- **A later advertisement.** It replaces the stored one completely. The peer registry does this in four steps, and the
  order matters:
  1. It notifies the `_private.IPeerLifecycleObserver` components. They reconcile the stored tessages with the new
     advertisement, in their own transactions.
  2. It stores the advertisement in the database.
  3. It updates the peer in memory. So no tessage is bound according to an advertisement that isn't stored yet.
  4. It notifies the components again (`IPeerLifecycleObserver.AdvertisementAppliedAsync`). The outbox then decides
     which of the tevents that it holds for the peer are delivered.

  All of this happens before the connection to the peer loads its undelivered tessages, so a stranded tessage never gets
  into a delivery stream. A crash between the steps loses nothing: when the peer is discovered again, all steps run
  again. This also covers a tevent that is published while an advertisement is being recorded. Only a replacement that
  strands tessages can wait for an application's open transaction, because stranding writes to the outbox tables. A
  first discovery and an advertisement that only adds types never wait.
- **An advertisement that lacks earlier types.** With it, the peer itself declares that it no longer handles or
  subscribes to these types. This differs from a peer that is only down. The outbox compares the peer's undelivered
  tessages with each new advertisement. Those whose type the peer no longer accepts are **stranded**: the column
  `IsStranded` is set in the dispatching row. A stranded tessage is never delivered again, also not if a later
  advertisement contains the type again. It is never deleted, and stays visible until someone decides explicitly what
  happens to it: see [removing known peers](#removing-known-peers-not-implemented).
  - If the peer had already admitted the tessage and its acknowledgement was lost, the tessage is recorded as received
    when the peer rejects the next delivery and reports the last tessage that it admitted. See
    [Ordering](tevent-delivery-model.md#ordering).
  - Only the stranded rows remain. Tessages that are delivered later are deleted from the outbox as usual.
  - The outbox logs a warning, with a separate message for each kind. For **tevents**, the peer has ended its
    subscription, so nobody needs them. For **tommands**, an action was requested for which there is no handler any
    more, which is almost certainly a mistake in the deployment. The tommand is bound to its receiver, so an endpoint
    that takes over the handler doesn't get it.

## Removing known peers: not implemented

There is no operation that removes a known peer. An earlier version had one. It was deleted on 2026-07-24, because it
deleted exactly-once tessages in bulk, had no reviewed design and no administration API, and was used only by its own
tests. Without it, nothing is lost:

- **A discovered peer stays known.** If it has been replaced by another endpoint, several known peers handle its tommand
  types until the current handler is connected. A `Dispatching.MultipleHandlersForTessageTypeException` then names them.
- **For a required peer that never starts,** the held tevents accumulate. For best-effort tevents, publishing fails with
  an `Exceptions.BestEffortTeventQueueOverflowException` when the queue is full. For exactly-once tevents, there is no
  limit, as for any known peer that is down. At each start, the endpoint logs how many are held. It also logs a warning
  when 1,000 are held, and at each tenfold increase.
- **Undelivered exactly-once tessages for a peer that never returns** stay in the outbox, and have no other effect.
- **Stranded tommands** stay stored and visible.

The planned design has these steps. The exactly-once tier never deletes the content of a tessage:

1. **Subscriptions that a peer no longer has end through its advertisement,** as they do today.
2. **Someone decides explicitly about each kind of tessage without a receiver.** Tevents that nobody subscribes to any
   more can be archived. A tommand is an action that the domain requires. If it will never be executed, someone must
   decide for each tommand or each type to execute it elsewhere, to cancel it formally, or to archive it with a recorded
   decision. This is never done in bulk.
3. **All tessages that will never be delivered are moved to archive tables,** in one transaction in the same database.
   They can be queried there, and are never deleted. The report of each decision refers to them.
4. **Only then can a peer be removed.** The operation rejects the request while any tessage for the peer remains. So
   there can never be rows that are bound to a peer that isn't known, as the assertion in `Outbox.PeerLifecycleObserver`
   requires.
5. **Removing the storage of a retired endpoint,** which is its tables and its catalog entry, is part of the same work.
   It is rejected while the endpoint's process lock is held. See the todo comment at
   `ITessagingSqlLayer.IEndpointCatalogSqlLayer`.
6. **The administration bus provides all of this,** as its increments 6 and 7, when an application needs it: see [the
   design of the administration bus](TODO/tessaging-administration-bus.md).

## Handler availability: waiting sends and readiness

A tuery or a typermedia tommand can't be stored and delivered later, because its caller waits for the result. So
Tessaging provides three things for the time when its handler isn't available: a send waits, its exception explains what
is wrong, and an application can await the handlers before it starts to work.

### Waiting sends

A send waits if there is currently no route to exactly one handler of its type. It continues as soon as the endpoint
discovers a new peer, a known peer returns, or only one of several handlers remains. The wait uses the router's monitor
(`HandlerAvailability.IHandlerAvailability`). The condition is evaluated again each time the routes or the known peers
may have changed, so it isn't polled. The most common reason for a wait is that the handling endpoint restarts, and has
no route for a few seconds.

**A call can also find a route to an endpoint that can't execute it any more.** If the call certainly wasn't executed,
or is a tuery that the endpoint cancelled, `_private.WaitingTypermediaSend` waits for another route, and sends it again.
The `Transport.PeerExchangeFailedException` shows which case it is:

- **The endpoint rejected the call because it is stopping,** or cancelled a slow tuery because it hands over to its
  successor (`PeerExchangeFailedException.IsPeerStopping`). See [slow tueries in a
  handover](how-an-endpoint-stops-serving-its-callers.md#slow-tueries-in-a-handover).
  `ITypermediaRouter.CloseTypermediaRoute` closes the route permanently, because an endpoint that is stopping never
  continues.
- **No process could be reached at the endpoint's address** (`PeerExchangeFailedException.IsPeerUnreachable`). This
  happens, for example, in the time of up to a second between the crash of a process and the reconciliation pass that
  detects it. It also happens when another process than the connected one listens at the address: see [which instance a
  connection has reached](the-wire-protocol.md#which-instance-a-connection-has-reached).
  `ITypermediaRouter.SuspendTypermediaRoute` closes the route until the same process responds to a discovery
  query that was started after that.

Both close the connection for calls, and not the address, because the endpoint's next process can listen at the same
address. As long as the address of such a connection is registered, each reconciliation pass queries it. The delivery
streams of the connection aren't affected, so exactly-once and best-effort delivery don't depend on this.

**A call whose outcome is unknown is never sent again, with one exception:** a tuery whose connection was lost
(`PeerExchangeFailedException.IsConnectionLost`) is sent once more. `_private.WaitingTypermediaSend` sends it
immediately, and closes no route first. A lost connection doesn't show whether the process is gone, but the second
attempt does: a process that is gone can't be reached, which is the second case above. The endpoint's normal stop can't
use up this one retry, because it loses no connection. When a stopping process does close connections, it accepts no new
ones ([how an endpoint stops serving its callers](how-an-endpoint-stops-serving-its-callers.md)). If the call then ends
without a response, its exception always says that the outcome is unknown, because the first attempt may have executed
the tuery.

**The timeout:**

- **It is the endpoint's handler-availability timeout,** 30 seconds unless it is declared with
  `EndpointBuilder.SetHandlerAvailabilityTimeout`. All waits of one call share it. The time in which an endpoint has the
  call before it rejects or cancels it doesn't count. The time in which connecting fails does count
  (`HandlerAvailabilityTimeout.Countdown`).
- **It is the same whether the handler's endpoint is known and down, or no endpoint that handles the type is known**
  (Magnus, 2026-07-17). Only the exception differs.
- **It starts only when each registered address has been tried once.** For an endpoint, this has happened when its start
  completes. A client can be used as soon as it is built, so its first calls wait for this first.
- **A `Client.TypermediaClient` waits in the same way,** with the same code. It discovers endpoints through a registry
  as an endpoint does, and has its own handler-availability timeout
  (`TypermediaClientBuilder.SetHandlerAvailabilityTimeout`, 30 seconds by default). Disposing the client immediately
  ends its waiting calls. See [what differs between an endpoint and a
  client](how-endpoints-are-discovered.md#what-differs-between-an-endpoint-and-a-client).

**The exception shows what the sender knows.** It is thrown when the timeout expires, or immediately when the endpoint
is stopping:

| What the sender knows | Exception for a tuery or typermedia tommand | Exception for an exactly-once tommand |
|---|---|---|
| An endpoint that it knows handles the type, but isn't available | `Typermedia.HandlerUnavailableException` | None. The tommand is bound to that endpoint, and waits in the outbox. |
| No endpoint that it knows handles the type | `Client.NoHandlerForTypermediaTypeException` | `Exceptions.NoHandlerForTessageTypeException` |
| Several endpoints handle the type, and it can't choose | `Client.MultipleHandlersForTypermediaTypeException` | `Dispatching.MultipleHandlersForTessageTypeException`, which is internal |

- **The first two are different exception types on purpose.** Magnus: "Us knowing perfectly well which endpoint handles
  something, but it is currently unavailable, and us not knowing any handler for the tessage is dramatically different".
- **An endpoint is known if this sender has discovered it,** or if it is stored in an exactly-once endpoint's database.
  So a client that was built while its server was down throws a `Client.NoHandlerForTypermediaTypeException`, because it
  can't know what the server handles. For a tessage that is addressed to an endpoint, only that endpoint counts.
- **`HandlerUnavailableException.InnerException` says why the endpoint isn't available.** It is the first of these that
  exists:
  1. The failure of discovery's last query to the endpoint's address, if it failed after a call to that address had
     failed. For example, a process with another protocol version responded.
  2. The failure of the last call to that address, which isn't necessarily this call
     (`ITypermediaRouter.FindCallBlockingFailure`).
  3. The last failure of this call, before the connection was dropped.
  4. The failure to read the registry, in a client.

  It is null if nothing has failed, for example when the endpoint has left the registry, or is known only from the
  database.
- **`NoHandlerForTypermediaTypeException.FailedConnections` contains the registered addresses at which no process can be
  reached,** each with the reason, because the handler may be at one of them. This includes the address of a connected
  process that a call couldn't reach, because its next process may be the handler.
- **Several handlers are detected only when more than one of them is connected.** A call is sent as soon as one
  connected endpoint handles it.

**Some sends fail immediately,** with other exception types. These are programming errors, for which a wait would only
delay the exception: a type that isn't remotable, an unmapped type, or a type that breaks a design rule. A tuery or
typermedia tommand also fails immediately when the endpoint has stopped.

**An exactly-once tommand that is sent before its handler has been discovered waits too.** The wait comes before the
tommand is bound. So the tommand is still bound once, to one receiver, and exactly-once, in-order delivery isn't
affected.

**While the endpoint stops:**

- **No send waits any longer.** From the moment at which the stop is requested (`ITypermediaRouter.OnStopRequested`), a
  send that finds no route or receiver fails immediately, also if it was already waiting. The stop waits for the
  handlers of the admitted calls before it stops the router. So a handler that waited for another endpoint would delay
  the stop by up to the timeout. The disadvantage is that the send also fails if the other endpoint would have connected
  during the stop. A call that already failed to reach an endpoint throws a `Typermedia.HandlerUnavailableException`
  that contains the last failure, whatever routes there are by then.
- **An exactly-once tommand is still bound, and stored.** The stop drains the inbox after it has stopped the router, so
  a handler can still send one. It is bound to the handler that was connected when the router stopped, or else to the
  only known one. After the next start, it is numbered after everything that was committed to that receiver before it,
  and delivered. If there is no such receiver, the send throws immediately, because the endpoint discovers no more
  peers.
- **A tuery or typermedia tommand uses the current routes and, when the router has stopped, those that it had at that
  moment.** The connections stay open until the container is disposed. So work that the stop waits for, such as a tevent
  observer, can still call other endpoints. The stop closes the routes (`ITypermediaRouter.CloseTypermediaRoutes`)
  together with the typermedia loopback. It does so when the last work that it waits for has ended, or when that work is
  still running five seconds after the stop was forced.

### Readiness

`IEndpoint.AwaitReadinessAsync` completes when the endpoint can reach a handler for each given type. This is the case if
its own handler map handles the type, if an exactly-once tommand could be bound to a receiver, or if there is exactly
one route for a tuery or typermedia tommand. For a type that is addressed to an endpoint, there must be at least one
route. So readiness means exactly that a send wouldn't have to wait.

- **It awaits types, not peers.** So application code doesn't contain the topology of the deployment.
  `ReadinessTypes.FromAssemblyContaining` and `ReadinessTypes.FromNamespaceOf` collect the types by reflection. They
  include only remotable types with exactly one handler. An empty set, or a type of another kind, throws immediately.
  Tevents are excluded, because they can have any number of handlers, and are queued or stored if a subscriber isn't
  available.
- **What it provides that waiting sends don't:**
  - The application waits once at its start, instead of in its first calls.
  - An orchestrator's readiness probe can use it.
  - A mistake in the deployment is detected once, at the start, instead of by every call that times out.
- **When the timeout expires,** it throws an `Exceptions.EndpointNotReadyException`. This names each type that isn't
  available, and says whether a known peer handles it or no peer that has ever been discovered does.

**`EndpointBuilder.RequirePeers` is still needed,** although awaiting readiness makes it unnecessary in many cases
(Magnus, 2026-07-17). It covers two cases that readiness can't: a peer that only subscribes, so that there is no handler
to await, and an endpoint that must publish immediately after its start.

### Calls that never wait

`Typermedia.ILocalTypermediaNavigatorSession` never sends anything to another endpoint, so it doesn't depend on
discovery. A tommand that the sending endpoint handles itself doesn't either: its handler runs within the sender's unit
of work.

## Where it is specified

- **Known peers:** `Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler/` in
  `test/Compze.Tessaging.IntegrationSpecifications`, in the files `Peer_registry_tests.cs`,
  `Tevent_delivery_to_peers_that_are_down_tests.cs`, `Tommand_receiver_binding_tests.cs` and
  `Advertisement_shrink_tests.cs`.
- **Queues for disconnected peers, required peers for best-effort tevents, and unqueued peers:**
  `test/Compze.Tessaging.IntegrationSpecifications/Hosting/` and `test/Compze.Tessaging.Specifications/BestEffort/`.
- **Exactly-once tevents that are held for required peers:**
  `test/Compze.Tessaging.Specifications/ExactlyOnce/RequiredPeers/`.
- **Readiness, and exactly-once tommands that wait to be bound:**
  `test/Compze.Tessaging.IntegrationSpecifications/Readiness/`.
- **Waiting typermedia calls:** `test/Compze.Tessaging.Specifications/Typermedia/`, mainly in `UnavailableEndpoints/`.
