# The Compze tevent delivery model

This document explains how tevents get from the code that publishes them to the handlers that receive them: which
delivery guarantees exist, what determines the guarantee, how publishing and subscribing work, and what happens when a
tevent is sent to another process. Read [Tessaging](tessaging.md) first. [Compze
hosting](../../Compze.Hosting/dev_docs/hosting.md) explains how endpoints are built and hosted. The website describes
the guarantees for users, in [Delivery guarantees](https://compze.net/docs/tessaging/delivery-guarantees.html).

## Overview

### Tevents

A tevent is a type-routed event. A subscriber subscribes to a tevent type, and receives every published tevent whose
type is assignable to it. For example, if `IUserImported` inherits from `IUserRegistered`, which inherits from
`IUserEvent`, a subscriber to `IUserEvent` receives both imports and registrations. The publisher and the subscribers
don't need to know about each other. A tevent can have any number of subscribers. A tommand is the opposite: it has
exactly one handler, and other rules apply to it: see [Tommands are different](#tommands-are-different).

### Two independent properties

Two questions determine how a tevent is delivered:

- **Is it remotable?** That is, may it leave its process at all?
- **What is its delivery guarantee?**

These are independent of each other by design. `TessageTypes.IRemotableTevent` says only that the tevent may be sent to
other endpoints, and nothing about how. The guarantees are separate interfaces:
`TessageTypes.IMustBeSentTransactionally`, `TessageTypes.IMustBeHandledTransactionally`,
`TessageTypes.IAtMostOnceTessage` and `TessageTypes.IExactlyOnceTessage`. An earlier version of Compze treated the two
as one, so that every tevent that was sent to another endpoint was also durable and transactional. That was a mistake.

### The one design rule

Everything below follows from one rule:

> **The type of a tevent declares its delivery guarantee. The endpoint provides the delivery mechanisms. A subscriber
> can only choose the full guarantee, or observation, which has none.**

- **The type declares the guarantee.** Neither the publisher nor the subscriber chooses it. Every delivery honors the
  interfaces of the tevent. Publishing a `TessageTypes.IExactlyOnceTevent` means that it is delivered exactly once to
  its subscribers, and no parameter can weaken this.
- **The endpoint provides the mechanisms, and throws if one is missing.** The kind of the endpoint determines which
  mechanisms it has: the outbox, the inbox, and best-effort delivery. If a tevent requires one that the endpoint doesn't
  have, building the endpoint or publishing the tevent throws an exception. The guarantee is never weakened silently,
  because that would be a silent loss of data.
- **A subscriber gets the full guarantee, or observes.** A handler gets the full guarantee that the tevent declares. An
  *observer*, described below, gets none of it. There are no levels between these two, on purpose. The only reason to
  want less than the declared guarantee is to reduce its cost. But a lower level, such as deduplication without
  durability, would still need the storage of the inbox, and so would save nothing.

## The four ways to deliver a tevent

Each combination of a tevent and a subscriber uses one of four ways of delivery. Each lacks one property of the way
above it:

| Way | What it is | What it lacks |
|---|---|---|
| **Participation** | In the same process, immediately, within the publisher's transaction. If a handler fails, the publish fails. | |
| **Exactly-once** | Durable, from the outbox to the inbox. The handler runs in its own transaction. Tevents are deduplicated, and retried while their handling fails, for as long as the endpoint's `ExactlyOnce.RetryPolicy` allows. | It isn't part of the publisher's transaction. |
| **Best-effort** | Sent to the other endpoint. The handler runs in its own transaction. Nothing is stored, deduplicated or retried. | It isn't certain to arrive. |
| **Observation** | Only committed tevents, on separate threads, in order for each observer, without a transaction. | It has no transaction. |

The subscriber and the type of the tevent determine how it is delivered:

- **A handler in the publishing endpoint always participates.**
- **For a handler in another endpoint, the tevent's type decides.** A `TessageTypes.IExactlyOnceTevent` is delivered
  exactly once. Any other remotable tevent is delivered best-effort. The subscriber can't choose.
- **An observer always observes,** whatever the type of the tevent.

**The receivers of an exactly-once tevent are known peers.** These are the peers whose stored advertisement subscribes
to it, and not the endpoints that are connected when it is published: see [peers](peers.md). So a subscriber that is
down at that moment gets the tevent when it returns. For a peer that the endpoint requires, and hasn't discovered since
it started, every exactly-once tevent is stored, until the peer's advertisement shows which ones it subscribes to: see
[holding exactly-once tevents for required peers](holding-exactly-once-tevents-for-required-peers.md).

**The handlers of best-effort tevents are transactional too.** A handler that updates a read model needs its own changes
to be atomic. This makes the handler correct, and is independent of the delivery guarantee. Best-effort delivery lacks
only the certainty that the tevent arrives. The same applies to Typermedia: a call has no delivery guarantee, but a
tommand's handler runs in a transaction. Only observation runs without one.

## The tevent types: contracts, not mechanisms

The interfaces are in `Compze.Tessaging.TessageTypes`, in the package Compze.Tessaging.Abstractions:

- **`TessageTypes.ITevent`:** a type-routed event. By itself, it only allows participation, and never leaves its
  process.
- **`TessageTypes.IRemotableTevent`, which extends `TessageTypes.ITevent`:** it may be sent to other endpoints, with no
  further guarantee. **This is the interface for best-effort delivery.** There is no `IBestEffortTevent`, on purpose.
  "Best-effort" is the name of a delivery mechanism. As part of a type's name, it would mix the two independent
  properties again. "Remotable, with no other interface" and "delivered best-effort" mean the same.
- **`TessageTypes.IExactlyOnceTevent`, which extends `TessageTypes.IRemotableTevent` and
  `TessageTypes.IExactlyOnceTessage`:** it is certain to arrive. It is sent through the outbox, within the publisher's
  transaction, and handled through the inbox, in a transaction. It is deduplicated by its `ITessageWithIdentity.Id`. Its
  handling is retried when it fails, for as long as the receiving endpoint's `ExactlyOnce.RetryPolicy` allows: see [when
  the handling of a tessage fails](#when-the-handling-of-a-tessage-fails).
- **The interfaces that these are built from:**
  - `TessageTypes.IMustBeSentTransactionally`: sending it is part of a transaction, which requires the outbox.
  - `TessageTypes.IMustBeHandledTransactionally`: its handling is atomic. For an exactly-once tessage, the transaction
    also contains the record in the inbox that it has been handled.
  - `TessageTypes.IAtMostOnceTessage`: it has a `Tessaging.TessageId`, and the transactional effects of its handler are
    committed at most once each time it is sent. It says nothing about how it is sent. Calls of at-most-once typermedia
    tommands aren't deduplicated: if a caller posts the same tommand twice, it is executed twice.

### The wrapper identifies the publisher, and nothing else

Every tevent is wrapped in a `TessageTypes.IPublisherTevent<TTevent>` before it is routed.

- **If a tevent is published without a wrapper, Compze wraps it** in a `TessageBus.PublisherTevent<TTevent>` of its
  runtime type (`PublisherTevent.WrapIfNeeded`).
- **Routing uses only the type of the wrapper.** A subscription to a tevent type `T` is translated to a subscription to
  `TessageTypes.IPublisherTevent<T>` (`PublisherTevent.GetWrapperInterfaceType`). The type parameter is covariant. So
  this subscription matches the wrapper of every tevent that is assignable to `T`.
- **The wrapper is removed only when the tevent is delivered** to a subscriber that subscribed to the type of the tevent
  itself. A subscriber that subscribed to a wrapper type gets the wrapper.
- **The whole wrapped tevent is stored and sent,** with the type id of the complete wrapper type. Sending only the inner
  tevent would save receivers the mapping of wrapper types, but was rejected. The receiver then couldn't determine who
  published the tevent, and type ids already solve the problem. A type that is generated at run time is never stored or
  sent.

The wrapper identifies only the publisher. It declares no delivery guarantee:

- **The inner tevent declares the guarantee.** Because of covariance, a wrapper of an exactly-once tevent is a
  `TessageTypes.IPublisherTevent<IExactlyOnceTevent>`, and that is what the outbox and the router require.
- **The tevent's `ITessageWithIdentity.Id` is used for deduplication.** The outbox reads it once, where the type of the
  tevent is known statically. From there on, the request contains it separately.

## Publishing

There are two ways to publish. Which one to use depends on whether the caller runs in a **unit of work**, which is one
scope with one ambient transaction. They begin and complete together: see [the document on units of work in
Compze.Infrastructure](https://github.com/mlidbom/Compze.Infrastructure/blob/main/src/Compze.UnitOfWork/dev_docs/unit-of-work.md).
Code in a unit of work uses the unit-of-work publisher, which joins it. Other code uses the independent publisher, which
runs each publish in its own unit of work. The other interfaces for applications have the same two forms:
`TessageBus.IUnitOfWorkTommandSender` and `TessageBus.IIndependentTommandSender` send tommands, and
`Typermedia.ILocalTypermediaNavigatorSession` and `Typermedia.IIndependentLocalTypermediaNavigator` navigate the local
typermedia API.

### `IUnitOfWorkTeventPublisher`: publishing in the caller's unit of work

`IUnitOfWorkTeventPublisher.Publish` and `IUnitOfWorkTeventPublisher.PublishAsync` publish every kind of tevent. The
interfaces that the tevent's type implements determine where it goes:

- always to the handlers in the publishing endpoint, which participate: they run immediately, within the caller's
  transaction
- for a `TessageTypes.IExactlyOnceTevent`, also to the outbox, from which it is delivered after the commit
- for any other `TessageTypes.IRemotableTevent`, also to best-effort delivery, after the commit
- for a tevent that isn't remotable, to nothing else

**The synchronous and the asynchronous form differ only in how handlers run.** `PublishAsync` awaits the participating
handlers. `Publish` can run only handlers that were registered in their synchronous form. If one was registered in its
asynchronous form, `Publish` throws an exception before any handler runs, with a message that refers to `PublishAsync`.
A taggregate publishes with `Publish`.

**Neither writes the outbox rows of an exactly-once tevent immediately.** The outbox writes them just before the unit of
work commits: see [Ordering](#ordering). An asynchronous unit of work, which `ExecuteUnitOfWorkAsync` runs, awaits these
writes without blocking a thread. So several such units of work that a caller awaits together really run at the same
time. Any other unit of work writes the rows with synchronous commands while it prepares to commit.

**An ambient transaction is required.** Without one, publishing throws an exception, because there is no unit of work to
join. If the transaction rolls back, no other endpoint gets the tevent, because both kinds of remote delivery begin
after the commit. For a best-effort tevent, this doesn't make its delivery durable: it is only sent after the commit.

The reasons for this design:

- **Anything can publish.** A service that publishes a best-effort tevent for monitoring uses the same interface as
  everything else. A taggregate store also publishes its taggregates' tevents through it. So the store uses publishing,
  and doesn't own it. Tessaging has no knowledge of taggregates. The rule that only a taggregate publishes its own
  tevents belongs to Compze.Teventive. Its analyzer warns if this rule is broken: CompzeTeventive0007 (a taggregate's
  tevent is published from outside the taggregate).
- **Exactly-once delivery doesn't depend on the tevent store.** It requires only an ambient transaction, which is
  asserted, and the outbox, whose rows are part of that transaction. The tevent store uses this to commit its own
  changes and the tevent atomically, but publishing doesn't require it.
- **There is no publication mode of an endpoint.** Whether a tevent is sent to other endpoints, and with which
  guarantee, depends only on its type. Each endpoint has one `TessageBus.IUnitOfWorkTeventPublisher`. If a tevent
  requires a delivery mechanism that the endpoint doesn't have, publishing it throws an exception.

### `IIndependentTeventPublisher`: publishing in a unit of work of its own

This interface is for code that runs outside any unit of work. It is a singleton, so an application class can have it as
an ordinary constructor parameter. Each publish runs in its own unit of work, which has been committed when
`IIndependentTeventPublisher.Publish` returns, or when the task of `IIndependentTeventPublisher.PublishAsync` completes.
The difference between the two forms is the same as above.

If it is called within an ambient transaction, it throws an exception. Otherwise, `TransactionScopeOption.Required`
would silently join that transaction, and the publish wouldn't be independent. In a unit of work, use
`TessageBus.IUnitOfWorkTeventPublisher`.

### Scheduled tevents

`IUnitOfWorkTeventPublisher.PublishAt` publishes an exactly-once tevent at a later time. The website describes this in
[Scheduled tevents](https://compze.net/docs/tessaging/scheduled-tevents.html). It stores the tevent in the publisher's
own inbox, inside an internal tommand, `Inbox.ScheduledTeventPublication`. When it is due, the inbox handles this
tommand by publishing the tevent. The same unit of work deletes the row from the inbox.

- **The receivers are determined when the tevent is published, not when it is scheduled.** Magnus chose this on
  2026-12-04, and accepted that all subscribers get the tevent late if its publisher is down when it is due. The
  alternative was to send the tevent to its subscribers immediately, and to let each of them hold it until it is due. A
  subscriber that is added later would then miss it. Also, the transports, the inbox, the handling order and observation
  would all have to support tevents that have been admitted and aren't due.
- **A tevent of a taggregate can't be scheduled.** Its version, and whether it should be published at all, are known
  only when the taggregate changes.
- **A scheduled tevent can't be cancelled.** Its handler must check whether the tevent is still relevant.

### There is no way to publish regardless of the caller's transaction

This is on purpose, because nothing needs it. It could be useful for tracing or monitoring that must publish
immediately, whatever happens to the surrounding transaction. But without a real use, it isn't clear how it should work:
whether the tevent should be delivered in the caller's scope or in its own unit of work, and whether it should accept a
tevent that implements `TessageTypes.IMustBeSentTransactionally`.

A caller that needs this can suppress the ambient transaction, and publish through
`TessageBus.IIndependentTeventPublisher`. This makes it visible in the code that the publish doesn't depend on the
caller's transaction. If a real need arises, its requirements will determine the design.

## Subscribing

### Handlers: the guarantee that the tevent declares

Registering a handler with `ForTevent` says only that the endpoint handles these tevents. The type of each tevent
determines its guarantee:

- **A tevent that is published in the same endpoint:** the handler participates, within the publisher's transaction.
- **A `TessageTypes.IExactlyOnceTevent` from another endpoint:** it goes through the inbox. The inbox admits it in the
  order of the delivery stream, and stores it. It is handled in its own transaction, which first claims its row, and it
  is retried while its handling fails. The sender gets its acknowledgement when the tevent has been admitted, and never
  sends it again. So the receiving endpoint must ensure that it is handled, even after a crash. When the endpoint
  starts, it queues every tessage in the inbox that was admitted and not handled.
- **A best-effort tevent from another endpoint:** its handlers run immediately, in their own unit of work. Their changes
  are atomic, but the tevent isn't deduplicated or retried.

### `ObserveTevents`: observation

An observer is registered with `ILocalTessagingEngineBuilder.ObserveTevents`. It only gets the tevents, and doesn't
participate. It isn't part of the consistency model: it joins no transaction, and nothing that it does affects a unit of
work. An observer can rely on the following:

- **It gets only committed tevents.** A tevent that is published in the same endpoint is queued for its observers when
  its unit of work commits. If the unit of work rolls back, the tevent is never observed. A tevent from another endpoint
  has already been committed by its publisher, so it is queued when it arrives. An exactly-once tevent is queued when
  the inbox has stored it, after deduplication and before it is handled. Whether its handling succeeds makes no
  difference to observers.
- **It runs on separate threads.** `_private.TeventObservationDispatcher` calls observers, and never does so on the
  publisher's thread or a thread of the transport. So a failing observer never makes the publisher fail, and a slow one
  never delays it.
- **It gets tevents in the order of their commits.** Each observer has its own queue. So a read model that is updated by
  an observer gets the tevents in order, and a slow observer delays only itself. Tevents from the same endpoint come in
  the order in which their units of work committed and, within one, in the order in which they were published. Tevents
  from other endpoints come in the order in which they arrived.
  - *How the order is ensured:* a unit of work gets its position in each observer's queue while it prepares to commit.
    At that point, it has taken all its locks, and released none. When it has committed, its tevents can be observed. If
    it rolls back, its positions are removed. A callback after the commit would be too late. Another unit of work that
    waited for one of these locks could have committed, and run its callbacks, before.
  - *A tevent that a handler publishes in response to another one* is observed after that one.
- **A dynamic observer misses no commit.** If it is created while a unit of work is committing, that is, between the
  moment when the unit of work gets its positions and the end of its transaction, the new observer also gets a position
  for that unit of work. It gets these positions in the same order, and under the same lock. So it observes every unit
  of work that commits after `IDynamicTeventObservers.ObserveTevents` has returned. The changes of all others are
  already committed, so a read after that call sees them. Code that first creates the observer, and then reads, misses
  nothing.
- **It gets each tevent at most once.** An exactly-once tevent is queued for observers only when the inbox stores it for
  the first time, so deduplication applies to observers too. A best-effort tevent is delivered at most once anyway.
- **The order relative to handlers isn't defined.** Observers and handlers run independently of each other.
- **If it throws, the exception is reported, and the tevent isn't observed again.** The exception is logged. The
  disposal of an endpoint, and of the testing host, also throws it.
- **No tevent is dropped as long as the engine is stopped before its container is disposed.** The stop of an engine or
  an endpoint waits until the observers have observed every committed tevent. The disposal of an endpoint stops it
  first. The disposal of a container without an endpoint doesn't stop its engine. If the engine has been used and hasn't
  stopped, the disposal throws an exception, and drops the tevents that are still queued
  (`LocalTessagingEngine.Dispose`). In a test, the testing host also waits for the observers, so a test can't pass while
  tevents still wait to be observed.

**Administration tevents are different.** Compze publishes an `Administration.IAdministrationTevent` about the endpoint
itself. It can report a unit of work that rolled back. When its queue is full, tevents are dropped, and this is
reported. They can be observed only through `EndpointBuilder.ObserveAdministrationTevents`, and never through
`ObserveTevents`. See section 3 of [the design of the administration bus](TODO/tessaging-administration-bus.md).

Administration tevents are queued in a `Tevents.DroppingDispatchQueue`, and not in a .NET channel. The reason is that
every drop must be reported, even if no tevent is published after it. `ChannelWriter.TryWrite` reports a drop outside
the lock of the channel. So the reader could empty the channel and begin to wait before the drop is recorded, and it
would never be reported. `Tevents.DroppingDispatchQueue` records it under the same lock that protects its items.

### What is checked, and when

- **A subscription that requires more than the endpoint can provide makes the build fail.** This applies to a handler or
  an observer of a `TessageTypes.IExactlyOnceTevent`, and to a handler of a `TessageTypes.IExactlyOnceTommand`, in an
  endpoint without an inbox. It applies to observers too, although observing itself needs no inbox. The subscription of
  an observer is part of the endpoint's advertisement, and the inbox does the deduplication that an observer can rely
  on. An endpoint must not advertise a subscription whose guarantee it can't honor.
- **Every advertised type must have a possible route.** When the endpoint is built, it asserts that each advertised
  tevent subscription is to a wrapper of a remotable type, and each advertised TessageBus tommand is exactly-once or
  at-least-once. Otherwise, the subscription would silently never receive anything. Each router checks the same for the
  advertisements that it receives.
- **An endpoint that can do more than a tevent requires is fine.** An exactly-once endpoint delivers best-effort tevents
  as best-effort. A container without endpoints has no remote delivery at all, and all its subscribers participate.
- **Some cases can be detected only when a tevent arrives.** A subscription to a base type, such as
  `TessageTypes.IRemotableTevent`, can match an exactly-once tevent that another endpoint publishes. If the subscribing
  endpoint has no inbox, it rejects the tevent. The delivery then fails at the sender, and the tevent stays in the
  sender's outbox. It is never delivered with a weaker guarantee.

## Ordering

> **The tevents that are sent to an endpoint are delivered in the order in which they were sent.**

### Exactly-once tessages

Both ends of the delivery stream between a sender and a receiver ensure the order.

**The sender numbers the tessages after the commit.** A unit of work writes its outbox rows without a number, just
before it commits (`Outbox.UnitOfWorkBatch`). An asynchronous unit of work awaits these writes
(`AsyncWorkBeforeCommit`), and any other writes them while it prepares to commit. It takes no lock for which another
unit of work waits. So units of work that publish or send to the same receiver can commit at the same time. Then the
outbox's numbering (`Outbox.Numbering`) numbers the committed rows, with a counter for each receiver. It works in
rounds, one at a time across all processes of the endpoint, and numbers the rows in the order in which they were
written. So:

- If a unit of work committed before another one wrote its rows, its tessages come first in every stream.
- If two units of work committed at the same time, their tessages can come in either order, but in the same order in
  every stream.
- A row that is committed late is never skipped, because it has no number until a round finds it.

[How the outbox numbers each pair's tessages](how-the-outbox-numbers-each-pairs-tessages.md) contains the design and its
proof.

**The sender sends the lowest numbers first, in one request at a time.** The queue of the connection is sorted by
sequence number. The stream continues only when the receiver has acknowledged the previous request. A request contains
the consecutive sequence numbers at the beginning of the queue: at least one tessage, and at most 100 tessages or a
million characters of bodies. A gap in the numbers ends the batch, for example where a numbered row has been stranded.
If the stream is idle, a tessage is sent immediately and alone. Under load, a request contains everything that has
arrived during the previous one. So many tessages need only one round trip, and there is never more than one request in
flight. When the receiver has acknowledged the batch, the sender marks all its tessages as received in one update.

**Each tessage declares its predecessor.** For the first tessage of a request, this is the previous row in the stream
that has been received or can still be delivered. The sender reads it from its stored rows at each attempt. Each later
tessage in the request declares the one before it, because there can be no row between consecutive numbers. The declared
predecessor can be on the other side of a gap. A gap exists if a tessage was stranded, because the receiver's new
advertisement no longer accepts its type, or if someone deleted undelivered rows. For tessages whose type has been
removed, the `RemovedTypes.PendingTessageTypesRemovedException` contains the SQL for this.

**The receiver's inbox admits tessages only in the order of the stream.** It stores a high-water mark for each sender:
the number of the last tessage that it admitted.

- If the mark equals the predecessor that a tessage declares, the inbox admits the tessage.
- If the tessage's number is at or below the mark, the inbox acknowledges it as a duplicate.
- Otherwise, it rejects the tessage, and the sender tries again, beginning with the missing predecessor.

The inbox checks all tessages of a request, and then admits the new ones with one database command. When one tessage has
been admitted, the next one declares it as its predecessor. So the inbox either admits the whole batch, apart from
duplicates at its beginning, or rejects all of it. The new rows and the new mark are committed together.

**A rejection contains the receiver's mark.** If the mark is higher than the predecessor that the sender declared, the
receiver has admitted a tessage of which the sender has no record. Its acknowledgement was lost because of a crash or a
broken connection, and the sender won't send it again. Without a special rule, the sender would declare the same
predecessor in every attempt, and the stream would stop permanently. The rule depends on what the sender finds at the
number of the mark:

- **A stranded row.** The receiver returned with an advertisement that no longer accepts the type. The sender marks the
  tessage as received, and declares it in its next attempt. If the receiver had admitted a whole batch that was then
  stranded, only its last tessage is marked as received. The sender can't distinguish the others from stranded tessages
  that were never delivered, so they stay stranded.
- **No row,** because someone deleted it. The sender logs a warning, and declares the number that the receiver reported
  when it sends the rejected tessage again (`TessagingConnection.ExactlyOnceDeliveryStream.UnrecordedAdmission`). It
  does this only for a number that the receiver reported, that is between the declared predecessor and the rejected
  tessage, and at which there is no row. And it does it only for the rejected tessage, so nothing of it remains when
  that tessage has been delivered. The order is preserved. The receiver still admits only a tessage that declares its
  mark, and no tessage gets a number between the two later, because numbers only increase.

If the mark is at or above the number of the rejected tessage, the sending endpoint stops with a fatal failure, because
a receiver never rejects a tessage that it has. If the mark is lower than the declared predecessor, the sender retries
with an increasing delay, as after any other rejection.

**The inbox queues tessages for their handlers and observers in the order in which it admitted them.** It processes one
request at a time from each sender, from before it stores the tessages until they are queued. If the same tessages
arrive again meanwhile, for example on a new connection after the first one was lost, the second request waits. So it is
acknowledged as a duplicate only when the tessages have their positions in the queues. The tessages that the sender
sends after that come behind them.

**The order survives a restart of the sender.** After the restart, the stream loads the undelivered tessages into its
sorted queue, and begins with the oldest. The inbox's rule applies in any case.

### Best-effort tevents

**A subscriber gets them in order, also after it was down.** The publisher has a queue in memory for each known
subscriber, independent of the connection: see
[peers](peers.md#best-effort-tevents-queued-while-a-peer-is-disconnected). When a delivery fails, the stream pauses. The
one tevent that was in flight is dropped, and a warning is logged. It isn't sent again, because the receiver doesn't
deduplicate best-effort tevents, and could handle it twice. Everything behind it stays in the queue, in order, until the
peer responds to a probe or connects again. So a tevent is never skipped while later ones continue to be delivered
without interruption.

- **The publisher loses a tevent only in these cases:** it was in flight when a delivery failed, the publisher's process
  ended, or the peer is declared with `EndpointBuilder.DoNotQueueTeventsFor`. If the queue already contains 10,000
  tevents, the publish fails with an exception that names the peer and the limit.
- **A tevent gets its position in each queue while its unit of work prepares to commit,** when it has taken all its
  locks. It is delivered after the commit. So the queue contains the tevents in the order in which their units of work
  committed, whichever ran its callbacks first.
- **The subscriber sends the acknowledgement after the handlers have run.** Only one tevent is in flight at a time, so
  tevents are also handled in order.

**A subscriber also gets them in order across the publisher's instances.** The queue belongs to one instance of the
publisher. A new instance, after a restart or a handover to another process, has a new queue and a new connection. Each
best-effort tevent contains the id of its publisher instance. The subscriber handles the tevents of one instance at a
time. Those of a newer instance wait until it has finished with the previous one: until its tevent in flight has been
handled, its connection has ended, or ten seconds have passed. Everything that the previous instance delivers after that
is dropped. The time when each instance started determines which one is newer, and not the order in which their tevents
arrive. See [best-effort delivery across a publisher's
instances](best-effort-delivery-across-a-publishers-instances.md).

### When best-effort delivery starts or resumes

A subscriber can register a handler for a publisher with
`IBestEffortSubscriptionNotifications.OnDeliveryStartedOrResumedFrom`. It is notified when the publisher has started its
best-effort delivery to the subscriber, and again each time when the subscriber may have missed a tevent. The handler
then reads the publisher's state again. The website describes this in [Refreshing a subscriber after a
gap](https://compze.net/docs/tessaging/delivery-guarantees.html#refreshing-a-subscriber-after-a-gap).

**The publisher sends a notice, in a separate request** (`BestEffortDelivery.DeliveryStartedOrResumedNotice`). Only the
publisher knows when it has registered the subscriber's subscriptions, and when it has dropped a tevent. Sequence
numbers in the tevents wouldn't be enough, because the lost tevent can be the last one that the publisher ever
publishes.

- **When a notice is sent:** when a delivery stream to the subscriber starts, and after a failed delivery. In the second
  case, an unqueued peer gets it immediately, and any other peer when it has responded to the probe, and its queue
  resumes.
- **Notices have numbers** (`BestEffortDelivery.BestEffortAttachment`). The publisher sends the latest number until the
  subscriber acknowledges it. An acknowledgement applies only to the number that was sent. So if a tevent is lost during
  the exchange, another notice follows. Each attempt can take five seconds. The first retry follows after 100
  milliseconds, and the delay doubles up to 6.4 seconds.
- **The subscriber acknowledges a notice before its handler has run.** If the handler fails, it is retried, with the
  same delays.
- **The subscriber asks the publisher to confirm its subscriptions**
  (`BestEffortDelivery.SubscriberConfirmationRequest`), until it has received a notice from the publisher's current
  instance. If the publisher still has a connection to an earlier instance of the subscriber, it then discovers the
  subscriber again.
- **A unit of work can commit after the subscriber has read the state, although it determined its receivers before the
  subscriber was connected.** The subscriber would then miss its changes, although no delivery failed. So the streams to
  subscribers with such handlers get increasing numbers when they start. Each publish reads the last number before it
  determines its receivers, and compares it when it commits, even if it has no receivers
  (`BestEffortAttachments.CheckNewSubscribersOnCommit`). If the stream of a matching subscriber has started in between,
  that subscriber gets another notice. The first notice doesn't wait for such units of work, because one that runs for a
  long time would delay it.

**The receivers are determined before the tevent is serialized** (`BestEffortTeventDeliveryLeg.PublishBestEffort`). So a
tevent without receivers isn't serialized. For a tevent of 75 KB, this reduced the median duration of such a publish
from 7.7 ms to 0.03 ms.

### When a tevent can't be received

**If an endpoint can't store an arriving exactly-once tessage in its inbox, this is a fatal failure.** It indicates a
defect. The endpoint stops, and the tessage isn't lost, because it isn't acknowledged and stays in the sender's outbox.
A handler that fails is something else, and is described next.

### When the handling of a tessage fails

The inbox handles its exactly-once tessages one at a time, in the order in which it admitted them. So if the handling of
a tessage fails, the tessages behind it wait. The tessage is retried twice immediately, and then with a delay that
increases from one second to a minute.

- **When it gives up.** The *failing duration* is the time for which the handling of the tessage has been failing while
  the endpoint runs and can reach its database. It is stored with each failed handling attempt, so it accumulates across
  restarts. When it reaches the limit of the endpoint's `ExactlyOnce.RetryPolicy`, 5 minutes by default, the tessage is
  marked failed in its inbox row. The endpoint continues with the tessages behind it. This is the only case in which the
  order of ordered tessages isn't preserved. With `RetryPolicy.RetryForever`, it never happens.
- **A tessage that can't be deserialized is marked failed at the first attempt,** because a retry can't fix this, unless
  the policy is `RetryPolicy.RetryForever`.
- **An attempt counts only if the endpoint could record it.** If the endpoint can't reach its own database, the endpoint
  is failing, and not the tessage. The tessage then waits in its position, and the time doesn't count.
- **Stopping the endpoint** ends the delay before a retry, and stops the handling before the process lock is released.
  The tessage and those behind it stay unhandled in the inbox. The next start queues them again, in the order in which
  they were admitted. If the token of `IEndpoint.StopAsync` is cancelled, the handling stops immediately, in any phase,
  and the tokens of the running handlers are cancelled. An attempt that fails after the handling has stopped doesn't
  count, and its tessage also stays unhandled.

### Retrying a failed tessage

An administrator can retry a failed tessage (`FailedTessageResource.Retry`). **It is then handled exactly once, but not
in its original order.** The retry is one conditional update, which changes the status from `Failed` to `UnHandled`, and
sets the failing duration to zero. If the update changed the row, the inbox reads the type and the body, which never
change, and queues the tessage like any other. With `HandlingOrder.Ordered`, it goes to the end of the queue. With
`HandlingOrder.Unordered`, it is handled as soon as possible.

- **Why it is handled exactly once.** A tessage that is marked failed has never been handled successfully, because the
  unit of work of every attempt rolled back. A handling attempt still requires the status `UnHandled`. The claim, the
  changes by the handler and the deletion of the row are still committed together.
- **Two retries at the same time,** or one that is delivered twice: only the update that changes the row queues the
  tessage. The other finds no failed tessage, and does nothing.
- **A retry while the tessage is being marked failed.** The inbox first marks a tessage as failed in the database, and
  then removes it from its queue. So changes between failed and unhandled run one at a time, each together with its
  change to the queue (`Coordinator.MarkFailedExclusivelyAsync` and `Coordinator.RetryExclusivelyAsync`). If a retry
  finds that the tessage is still in the queue or being handled, it does nothing, and doesn't change the row.
- **Why the order isn't restored.** When the tessage was marked failed, the endpoint continued with the later tessages.
  The retried tessage is handled after those that have been handled meanwhile. The high-water mark never decreases, so
  the retry doesn't affect the sender's delivery stream.
- **Crashes.** Before the commit of the update, the tessage is still marked failed. After the commit, and before the
  tessage is queued, its status is `UnHandled`, and the next start queues it.
- **A failed tessage belongs to the endpoint whose inbox admitted it,** as an outbox row belongs to its receiver. If
  someone uses a `FailedTessageResource.Retry` from before a restart, it reaches the endpoint's next process, which has
  the same `Endpoints.EndpointId`.

### Unordered handling and ordering partitions

**A handler registration can select unordered handling.** Each registration method for handlers of exactly-once tessages
has a parameter of the type `TessageBus.HandlingOrder`. With the default, `HandlingOrder.Ordered`, tessages are handled
as described above. With `HandlingOrder.Unordered`, the inbox handles a tessage as soon as possible, at the same time as
others.

- **A tevent is unordered only if all its handlers in the endpoint are.** A tevent without handlers is ordered, because
  it only has observers, and these get the tevents in order.
- **The tessages are admitted once and in order in any case.** Only the handling is unordered.
- **An unordered tessage that keeps failing blocks no other.** It is marked failed when the retry policy gives up.
- **At most 20 handling attempts run at the same time,** ordered or not. A tessage that waits for its retry delay
  doesn't count. When the delay has ended, it gets the next free place, before any other queued tessage. Handlers of
  nontransactional tommands have their own limits.
- **The inbox reads the handling order from the handler map when it queues a tessage,** also after a restart.

**An endpoint can divide its ordered tessages into ordering partitions,** with
`ExactlyOnceEndpointBuilder.PartitionHandlingOrderBy`. The website describes this in [Ordering
partitions](https://compze.net/docs/tessaging/ordering-partitions.html). An ordered tessage then waits only for the
earlier tessages in the same partition, and for those for which the partitioner returns null.

- **Null means "ordered among all the others"** (Magnus, 2026-12-14). So a partitioner removes only the order between
  partitions, and a tessage that nobody thought of retains the order that it had. If such tessages were ordered only
  among themselves, no tessage could be made to wait for all partitions. At-least-once tommands are an exception. For
  them, null means unordered, as without a partitioner. Otherwise, all at-least-once tommands of an endpoint would begin
  to block others as soon as the endpoint declares a partitioner (Magnus, 2026-12-18).
- **A partitioner that throws stops the endpoint** (Magnus, 2026-12-18). It is a fundamental part of how tessages are
  handled. Without its result, the endpoint can't determine the order. So it must not throw.
- **No tessage waits for a partition that is offline** (Magnus, 2026-12-15). Otherwise, the next tessage without a
  partition would block the whole endpoint for as long as any partition is offline. The inbox holds the tessages of an
  offline partition outside the queue, in their order. They don't count as in flight. When the partition is online
  again, they go to the end of the queue.
- **A partition is determined in memory, and is never stored or sent.** So delivery, admission and deduplication don't
  depend on partitions, and the endpoint's next process can use a different partitioner. The partitioner is called
  before the lock of the coordinator is taken, because it is the application's code.

**Tessages that the endpoint sends to itself** get a position in the queue before their sender has committed. Other
tessages that the endpoint sends to itself wait behind that position, if they must stay in order with it. Tessages from
other endpoints don't.

**When the endpoint stops,** it also waits for unordered tessages that can still be handled, even while an ordered
tessage waits for a retry.

### The timeout of the handling transaction

The transaction of every unit of work times out after 45 seconds (`TransactionScopeBX.DefaultTimeout`), so that a thread
that hangs can't hold its locks forever. Each registration method for handlers of exactly-once tessages has the
parameter `transactionTimeout`, which replaces this timeout for the unit of work in which the inbox handles the tessage.
A tevent gets the longest timeout of its handlers. A handler without the parameter counts with the default. If the
parameter is longer than `TransactionManager.MaximumTimeout`, the registration throws an exception, because .NET would
silently use the shorter time. When the transaction times out, the claim and the changes by the handler roll back, and
the attempt counts as failed. A handler that runs in the unit of work of its sender or publisher runs within the timeout
of that unit of work.

## Tommands are different

A tommand has one sender and exactly one handler. So its type determines everything, and its receiver can't choose
anything. The type of a `TessageTypes.IExactlyOnceTommand` declares that it is delivered exactly once, in transactions,
and asynchronously. It is sent with `IUnitOfWorkTommandSender.SendAsync`, or its synchronous form
`IUnitOfWorkTommandSender.Send`. There are three cases:

- **The sending endpoint handles it.** Its handler runs immediately, within the sender's unit of work. No delivery
  mechanism is involved, and it is handled exactly once because everything happens in one transaction: see
  [Tessaging](tessaging.md#the-consistency-model).
- **The sending endpoint handles it, and its handler is deferred or nontransactional.** The endpoint stores the tommand
  in its own inbox, within the sender's transaction, just before it commits. After the commit, a deferred handler runs
  in a unit of work of its own, and a nontransactional one outside any transaction. Deferred tommands are handled in the
  order in which their senders committed, unless the handler is unordered. A row in the inbox's admissions table
  represents the endpoint's stream to itself. Each sender locks this row, so units of work that send to the endpoint
  itself commit one after another.
- **Another endpoint handles it.** The tommand is bound to one receiver when it is sent: the only connected endpoint
  that handles its type or, if none is connected, the only known peer that handles it. So the send doesn't fail if a
  known handler is down, and the handler gets the tommand when it returns. All tessages between the two endpoints go
  through their one ordered delivery stream, and the receiver deduplicates them. So delivery is exactly-once and in
  order. If the receiver is replaced by an endpoint with another `Endpoints.EndpointId`, a tommand that has already been
  sent still waits for its own receiver. Only new ones are bound to the new endpoint. See
  [peers](peers.md#exactly-once-tommands-bound-to-one-receiver-when-they-are-sent).

A request that is executed immediately in the same process, without delivery, is a strictly local tommand of Typermedia.
Observation and best-effort delivery exist only for tevents. A tevent can have any number of subscribers that its
publisher doesn't know, so the publisher can't decide which durability each of them needs.
