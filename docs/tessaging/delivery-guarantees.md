# Delivery guarantees

The type of a tessage declares its delivery guarantee, and the endpoints honor it. Neither the code that publishes or sends
the tessage nor the code that handles it chooses the guarantee. Compze never silently weakens a guarantee. If an endpoint can't
honor what a type declares, an exception is thrown when the endpoint is built or when the tessage is published. If this shows
only when a tessage arrives, the endpoint [rejects the tessage](#receivers).

## The four ways a tevent reaches a handler

Each way lacks one property of the way above it:

| | What happens | What it lacks |
|---|---|---|
| **Participation** | Handlers in the publishing endpoint run within the publisher's transaction, before the publish returns. If a handler fails, the publish fails. | |
| **Exactly-once** | The tevent is stored in the publisher's transaction. Each subscribing endpoint handles it in its own transaction, which commits exactly once. | It isn't part of the publisher's transaction. |
| **Best-effort** | The tevent is sent to the subscribing endpoints, which handle it in their own transactions. It isn't stored, deduplicated or retried. | It isn't certain to arrive. |
| **Observation** | [Observers](observing-tevents.md) get committed tevents, outside every transaction. | It has no transaction. |

These rules decide how a tevent reaches a handler:

- **Every handler in the publishing endpoint participates,** whatever the tevent's type.
- **A handler in another endpoint gets the tevent exactly once or best-effort,** as the tevent's type declares: exactly once
  for an `IExactlyOnceTevent`, and best-effort for any other `IRemotableTevent`. An `ITevent` that isn't remotable never
  leaves the endpoint that publishes it.
- **An observer always gets the tevent through observation,** whichever endpoint it is in.

A tevent is sent to other endpoints only when the publisher's transaction commits. If the transaction rolls back, no other
endpoint receives the tevent.

An at-least-once tommand of a [nontransactional tommand handler](nontransactional-tommand-handlers.md) is stored and delivered
in the same durable stream as exactly-once tessages. The handler's work outside the database is unordered, unless the endpoint
assigns the tommand to an [ordering partition](ordering-partitions.md). Later ordered tessages can be handled while it runs. The
tessages in its result get their place in the outgoing streams when the result commits.

## Exactly-once delivery

An exactly-once tevent or tommand is written to the sending endpoint's outbox within the sender's transaction. So it is sent
if, and only if, the sender's change commits. The outbox retries the delivery until the receiving endpoint has stored the
tessage in its inbox, despite network failures and restarts on either side. The receiving endpoint deduplicates it by its
`Id`, and handles it in a transaction that also records that it was handled. So the transactional effects of its handler
commit once.

### Receivers

- **A subscriber that is down gets the tevent when it returns.** An exactly-once tevent is sent to the publisher's *known
  peers* that subscribe to it. The known peers of an endpoint are all endpoints that it has discovered, connected or not, with
  the types that each of them handles and subscribes to. A tevent isn't stored for a subscriber that the publisher hasn't
  discovered yet, unless the publisher requires that endpoint. See [Required endpoints](#required-endpoints).
- **A tommand is bound to one receiver when it is sent.** This is the connected endpoint that handles its type or, if none is
  connected, the one known endpoint that handles it. If that endpoint is down, the tommand waits for it. If several connected endpoints
  handle the type, [the send waits](readiness-and-waiting-sends.md#waiting-sends) until only one is.
- **A best-effort endpoint can't receive exactly-once tevents,** because it has no inbox. If it subscribes to an exactly-once
  type, building it throws an exception. But a subscription to a base type, such as `IRemotableTevent`, can match an exactly-once
  tevent that another endpoint publishes. The best-effort endpoint rejects that tevent when it arrives. The tevent stays in the
  publisher's outbox, and the publisher logs a warning and retries the delivery. Later exactly-once tevents for that endpoint wait
  behind it. To receive such tevents, use an exactly-once endpoint.

### Order

- **An endpoint receives tessages from another endpoint in order,** both tevents and tommands, across restarts on either side.
  - The tessages that one transaction sends arrive in the order it sent them.
  - If a transaction begins to commit after another has committed, its tessages arrive after those of the other.
  - If two transactions commit at the same time, so that neither could see the other's changes, their tessages can arrive in
    either order. The order is the same in every endpoint that both send to.
  - Transactions that send to the same endpoint don't wait for each other to commit.
- **An endpoint handles its exactly-once tessages one at a time, in the order they arrived.** There are two
  exceptions: tessages with [unordered handlers](#handler-options), and endpoints that preserve the order only within each
  [ordering partition](ordering-partitions.md). An application can also take a partition
  [offline](offline-ordering-partitions.md). Its tessages then wait, unhandled, until it is online again.
- **An endpoint doesn't start while it has unsent tessages whose type no longer exists in its code,** because it could deliver
  neither them nor the tessages after them. The same applies to tessages that it hasn't handled yet, and to scheduled tevents.
  See [Deleting a tessage type](administration.md#deleting-a-tessage-type).

### Failures and retries

- **A tessage whose handler fails is retried, by default for 5 minutes.** When a handler throws, its transaction rolls back.
  The endpoint retries the tessage a few times immediately, and then with a delay that increases from a second to a minute.
  Meanwhile, the ordered tessages after it wait.
- **Then the tessage is marked failed.** It isn't handled again, not even after a restart, until someone retries it. See
  [Administering endpoints](administration.md). The endpoint continues with the next tessage.
- **Only the time when the endpoint runs and can reach its database counts,** and it is accumulated across restarts. When the
  database can't be reached, the endpoint is failing, not the tessage.
- **The endpoint's `RetryPolicy` decides when to give up.** Override it in the declaration of an exactly-once endpoint, or set
  it on the builder. `RetryPolicy.GiveUpAfter(...)` gives up after another time. `RetryPolicy.RetryForever` never gives up, so
  the order is always preserved, however long the later tessages must wait.
- **A tessage that the endpoint can't deserialize is marked failed at its first handling attempt,** because a retry can't fix
  that. The endpoint continues with the next tessage. With `RetryPolicy.RetryForever`, the tessage retains its place in the
  order until a deployment of the endpoint can read and handle it.

[!code-csharp[](delivery-guarantees.cs#declaring_a_retry_policy)]

### Handler options

- **Unordered handling.** Pass `HandlingOrder.Unordered` when you register a handler. The endpoint then handles its tessages as
  soon as it can, whatever arrived before them, up to 20 at the same time. One that keeps failing doesn't block any other. The
  handler runs concurrently with the endpoint's other handlers, so use locks for state in memory that they share. A tevent is
  handled unordered only if all its handlers in the endpoint are unordered.
- **Transaction timeout.** Pass `transactionTimeout` when you register a handler to change how long the transaction that
  handles a tessage can run. The default is 45 seconds. Increase it for a handler that waits, for example, a minute for
  something outside the database. The maximum is .NET's `TransactionManager.MaximumTimeout`, which is 10 minutes unless the
  process raises it. A tevent gets the longest timeout of its handlers. If the transaction times out, it rolls back, and the
  tessage is retried as after any failure. A transaction holds its locks while it runs.
- **Cancellation.** A handler can have a `CancellationToken` as a parameter, after the unit of work. For a tessage that the
  endpoint received, a [forced stop](endpoints.md#stopping) of the endpoint cancels the token. For a handler that runs within a
  send or a publish, it is the token that was passed to `SendAsync` or `PublishAsync`.

A handling attempt that a stop cancels doesn't count toward the retry policy. The tessage retains its place in the order, and is
handled when the endpoint starts again. Failed attempts that were recorded before the stop still count. If the endpoint loses
the database's response to a write, it holds its process lock until the database has either committed or rolled back that write.

> [!WARNING]
> A handler must not wait for other work that needs a connection to the same database, such as another unit of work, or a call
> whose handler writes to the database. The endpoint claims the tessage, runs its handler and records it as handled in one
> transaction, which holds a database connection and its locks until it commits. If handlers that wait in this way hold all
> connections in the connection pool, there is none left for the work that they wait for. Do slow work outside the database
> after the commit, in a [nontransactional tommand handler](nontransactional-tommand-handlers.md), which runs outside any
> transaction.

## Best-effort delivery

A best-effort tevent is sent to each endpoint that subscribes to it. The handlers there run in a transaction, so their effects
are atomic. The tevent isn't stored, deduplicated or retried. If a handler throws, the exception is logged, and the handler
isn't run again.

A publisher doesn't drop tevents just because a subscriber is down:

- **They are queued while a subscriber is down.** The publisher has a queue in memory for each endpoint that it knows as a
  subscriber. Tevents that are published while that endpoint is down are delivered, in order, when it returns.
- **They arrive in order, also when the publisher restarts.** A subscriber receives a publisher's tevents in the order they
  were published. Each start of the publisher, such as when its process restarts or hands over to a new process, creates a
  new instance of it. The subscriber finishes with the old instance before it handles any tevent from the new one. It waits
  until it has handled the last tevent that the old instance may still be delivering, or until the old instance's connection
  closes, but for at most ten seconds on the subscriber's registered `TimeProvider`.
- **A queue holds at most 10,000 tevents.** A publish that would exceed this fails with a
  `BestEffortTeventQueueOverflowException` that names the subscriber.

These tevents can be lost:

- those published before the publisher discovered the subscriber for the first time, unless the publisher requires it
- the one that is being delivered when a delivery fails
- those that are queued when the publisher's process ends
- those that an old instance of the publisher delivers after the subscriber has switched to a new instance

After a failed delivery, the queue pauses until the subscriber responds again. The tevents after the lost one are then
delivered in order. None of them is skipped.

You can change this for individual endpoints:

- **`RequiredPeers`** lists endpoints for which the publisher holds all tevents until it discovers them. See
  [Required endpoints](#required-endpoints).
- **`UnqueuedPeers`** lists subscribers for which the publisher queues nothing while they are disconnected. A subscriber that is
  disconnected at the publish doesn't get the tevent, even if it reconnects before the transaction commits. When it disconnects,
  its queue is discarded. When a delivery fails, that tevent and all tevents queued after it are discarded.

A tevent is serialized once for all its subscribers, within the publisher's transaction, and not at all if no queue accepts it.
The handlers in the publishing endpoint participate in either case.

## Required endpoints

A publisher delivers a tevent to the endpoints that it knows subscribe to it. It knows nothing about an endpoint that it hasn't
discovered yet, such as one that is deployed for the first time. If an endpoint is down when the publisher starts, the publisher
knows only its earlier subscriptions, and the endpoint's next version may add more. To make the publisher hold tevents for
such an endpoint, list it in `RequiredPeers`, in the publisher's declaration, or pass it to `RequirePeers`, on its builder:

[!code-csharp[](delivery-guarantees.cs#requiring_an_endpoint)]

**Each time the publisher starts, it holds every tevent that it publishes for each required endpoint, until it discovers that
endpoint.** Then it delivers those that the endpoint subscribes to, in order, and drops the rest. So the two can start in either
order. Publishing never waits for a required endpoint. If one required endpoint is missing, this doesn't delay the others.

| | Exactly-once tevents | Best-effort tevents |
|---|---|---|
| **Where they are held** | In the publisher's outbox, stored in the publishing transaction. | In memory. |
| **When the publisher restarts** | They are still held. | They are lost. |
| **If the endpoint is also in `UnqueuedPeers`** | They are held. | They aren't held. |
| **Limit** | None. A warning is logged at 1,000 tevents for an endpoint, and at each tenfold increase. | 10,000 for each endpoint, as [above](#best-effort-delivery). |

- **An exactly-once endpoint can list another endpoint in both `RequiredPeers` and `UnqueuedPeers`.** Then only exactly-once
  tevents are held for it. It gets best-effort tevents only while it is connected. Use this for an endpoint that must get every
  exactly-once tevent, and that [reads the current state](#refreshing-a-subscriber-after-a-gap) of the rest when it returns.
  Building a best-effort endpoint with this combination throws an exception. It publishes no exactly-once tevents, so nothing
  would be held.
- **After the discovery, a required endpoint is a known peer like any other,** until the publisher restarts. The subscriptions
  that the publisher knows when it publishes a tevent decide whether the endpoint gets it, even if the endpoint is down.
- **The first discovery after the publisher's start decides which of the held tevents the endpoint gets.** For example, Shop
  requires Billing, both are replaced by new versions, one after the other, and only the new Billing subscribes to
  `OrderShipped`:
  - If Shop is replaced first, the new Shop discovers the old Billing, which is still running and doesn't subscribe to
    `OrderShipped`. Shop drops the ones that it held, and stores no more for Billing until it discovers the new Billing.
  - If Billing is replaced first, it gets every `OrderShipped` that the new Shop publishes.
- **Require only an endpoint that will start at some time.** If it never does, the tevents that are held for it accumulate. When
  a later version of the publisher stops requiring it, no more tevents are held. Those that are already held stay until the
  endpoint is discovered, or until [you delete them](administration.md#tevents-held-for-a-required-endpoint).

## The types a publisher must know

A subscription identifies a type by its [type id](~/docs/type-ids.md). A publisher ignores a subscription to an id that it
doesn't map, because the subscription may be to a type that it never publishes.

**So if you merge a type into another, its publishers must still map the old id,** with `ReadRetiredTypeAs`, for as long as any
subscriber may run a version from before the merge. Such a subscriber still subscribes to the old id. A publisher that no longer
maps it doesn't send the tevents to that subscriber, and reports no error, because neither endpoint can detect that something is
missing.

## Refreshing a subscriber after a gap

A subscriber can register a handler that runs when best-effort delivery from a specific publisher starts or resumes. The first
call confirms that the publisher has registered the subscriptions of this instance of the subscriber, and can deliver to it.
Each later call means that delivery has resumed after tevents may have been lost.

For example, an invoice list can use this to read a **baseline**, the billing endpoint's authoritative view of its current
invoices:

[!code-csharp[](delivery-guarantees.cs#reading_a_baseline)]

**In this handler, read the publisher's state. After that, apply the publisher's tevents to it.** When a new instance of the
publisher starts to deliver, the handler runs only after the subscriber has handled the old instance's last tevent. No tevent
from the old instance is handled after that. So an older tevent never overwrites what the handler read, and the state that it
read includes everything that the old instance didn't deliver.

Tevents can arrive both before and after such a read. If the state and the tevents have a version number, apply only the newer
one, also for changes to which items a collection contains. If they don't, read the state again for each tevent, and don't run
these reads concurrently with the baseline read. The application decides how to update its view.

How the handler runs:

- **It runs in a new scope, outside a transaction.** Each registered handler runs one call at a time.
- **It must be safe to repeat.** If it throws, the exception is logged, and the call is retried, first after 100 milliseconds.
  The delay doubles with each failure, up to 6.4 seconds, on the endpoint's registered `TimeProvider`.
- **Several possible gaps can cause a single call.** A notification that arrives while the handler runs causes another call.
- **The endpoint's stop cancels its token,** and waits for calls that are running.

What the notifications cover:

- **The last tevent.** The publisher can report a gap even if the lost tevent was the last one that it published.
- **A tevent published before the connection.** A transaction that published a tevent before the subscriber was connected, and
  committed afterwards, can also cause a notification.
- **Only a subscriber that the publisher can discover and reach.** If the subscriber restarts at the same address, and the
  registry doesn't show that it was gone, the subscriber must also discover the publisher, to identify itself as a new
  instance. Each attempt to send a notification times out after five seconds, and is retried.
- **No failures of handlers or observers.** The receiving endpoint reports those separately.

## Consistency: the endpoint is the boundary

After each unit of work, an endpoint is consistent, not eventually consistent. Everything that the handling of a tessage changes
in the endpoint, including the changes by the handlers of all tevents that it publishes there, commits in one transaction. Where
a handler is declared decides when it runs:

- **In the same endpoint: immediately.** The handlers of a tevent participate in the publish. A tommand whose handler is in the
  sending endpoint is handled immediately, within the sender's unit of work. It uses neither the outbox nor the inbox, and is
  handled exactly once because everything happens in one transaction.
- **In the same endpoint, with a deferred handler: after the sender has committed.** Register such a handler in
  `RegisterDeferredTommandHandlers` of an exactly-once declaration. It never runs within its sender's unit of work. The endpoint
  stores the tommand in its own inbox within the sender's transaction. After the commit, it handles the tommand exactly once, in
  a new unit of work. Tommands that the endpoint sends to itself are handled in the order their senders committed, unless
  the handler is unordered. A failing handler is retried according to the endpoint's retry policy. The sender doesn't wait for the
  handler, and doesn't get its exceptions.
- **In another endpoint: eventually,** with the guarantee that the tessage's type declares.

So moving a handler to another endpoint, or deferring it, changes consistency, and the declarations show this. The cost of
consistency within the endpoint is that everything runs in one transaction, and each participating handler makes it hold its
locks longer. If this costs too much, divide the endpoint, observe instead of participating, or send a tommand to a deferred
handler, or to another endpoint, that does the work later.

`Send` and `Publish` have the same guarantees as `SendAsync` and `PublishAsync`. They run on the calling thread, and so can run
only synchronous handlers, both a tevent's participating handlers and the handler of a tommand that is handled immediately. If one
of these returns a `Task`, they throw an exception before any handler runs. The message says to call the asynchronous method, or to
make the handler synchronous. Deferred handlers, and handlers in other endpoints, run later in their own units of work, so this
doesn't affect them. `Send` waits for a receiver, as `SendAsync` does. See
[Readiness and waiting sends](readiness-and-waiting-sends.md).

If work consists of several steps, and each must be durable, use a deferred handler for each step, which sends the next step to
the endpoint itself. When the sender of a step has committed, the step is certain to be handled, despite crashes and restarts. An
endpoint rejects such a tommand before it has started, and after its stop has ended. One that is sent while the endpoint stops is
handled when the endpoint starts again.

[!code-csharp[](delivery-guarantees.cs#deferring_a_tommand_handler)]

## What isn't there yet

- **Removing a known peer.** An endpoint knows every endpoint that it has discovered, and you can't make it forget one. If an
  endpoint never returns, the tessages for it accumulate: exactly-once tessages in the outbox, and best-effort tevents in memory,
  until the queue is full and publishing fails. While such tessages are in the outbox, you can't delete their types. See
  [Deleting a tessage type](administration.md#deleting-a-tessage-type).
