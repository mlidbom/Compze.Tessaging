# Holding exactly-once tevents for required peers

An endpoint can require a peer with `EndpointBuilder.RequirePeers`. This document describes how the outbox stores
exactly-once tevents for a required peer before it knows which of them the peer subscribes to. Read [how the outbox
numbers each pair's tessages](how-the-outbox-numbers-each-pairs-tessages.md) and [peers](peers.md) first. Magnus decided
the behavior on 2026-12-24, on the topic [Compze: let an endpoint await its first contact with a known
subscriber](cloyt:topic?id=14bf02fe353b434b9f06ed02a787f211).

## Summary

- **When an exactly-once tevent is published,** it is stored for every required peer that the endpoint hasn't discovered
  since it started, even if the peer isn't known to subscribe to it. In that case, the tevent is *held* for the peer.
- **A held tevent has ordinary rows in the outbox, and is numbered immediately, like any other tessage.** A row in a
  separate table marks it as held.
- **When the peer's advertisement arrives,** the outbox resolves the held tevents before it sends anything to the peer.
  For a tevent that the peer subscribes to, it deletes the mark. It deletes the other tevents.
- **A held tevent is deleted only if the peer doesn't subscribe to it according to the types with which it was
  published.** The outbox stores these types with the tevent, because a later build may have changed them.
- **After that, until the endpoint restarts,** each publish determines whether the peer is a receiver, as for any other
  peer.

This document uses two terms:

- **Discovered:** the peer's advertisement has been recorded since this endpoint started. When an endpoint starts, no
  peer is discovered, even if the database contains it.
- **Bound:** a tessage is bound to a receiver if the receiver was known to subscribe to it, or to handle it, when it was
  stored.

## What is stored

The table `«Name»_OutboxHeldTevents` has one row, a *mark*, for each held tevent and peer:

| Column | Type | Meaning |
|---|---|---|
| `EndpointId` | as in `«Name»_OutboxTessageDispatching` | the required peer |
| `TessageId` | as in `«Name»_OutboxTessageDispatching` | the tevent |
| `TypeClosureId` | the engine's GUID type | the types through which a subscription could match the tevent when it was published |

The primary key is (`EndpointId`, `TessageId`), so the held tevents of a peer are found with a seek. There is no other
index and no foreign key. With a foreign key, every deletion from `«Name»_OutboxTessageDispatching` would have to look
for a mark, also in endpoints that require no peer.

A held tevent also has its ordinary rows in `«Name»_OutboxTessages` and `«Name»_OutboxTessageDispatching`. They are
written in the same transaction as its mark.

The table `«Name»_OutboxHeldTeventTypeClosures` contains the type closures. It has one row for each type in a closure,
with the columns `TypeClosureId` and `TypeId`, which is the canonical string of a type id. In the code, a type closure
is a `StoredTessageTypes.TeventTypeClosure`.

- **A type closure contains every type from which a subscription that matches the tevent can be built.**
  `Routing.TeventTypeClosures` determines them. The parts of a constructed generic type are stored separately: its
  generic type definition, and its type arguments.
- **The id of a type closure is computed from its content.** So the same closure is stored only once, whichever build
  publishes. Two builds with different type hierarchies store two closures. A build that computed the id in another way
  would fail on the closures that are already stored, so a specification ensures that the computation doesn't change.
- **A type closure is stored before the first tevent that refers to it,** in its own transaction, and is never deleted.
  There are only a few dozen rows for each type of tevent.

**An existing database** gets the two tables when a build that has them uses it for the first time, because every
process runs the statements that create the schema. On SQL Server, these tables have their own `IF NOT EXISTS`, because
the one for the outbox's other tables creates either all of those or none.

**Going back to a version without these tables, 0.114.0-alpha or earlier,** is safe only if no tevents are held. Such a
version doesn't know the marks. It would deliver held tevents to which the peer never subscribed. It would also stop
with a fatal failure when it discovers a peer that it had never discovered before. The changelog contains the SQL that
deletes held tevents.

**Rejected: a column in `«Name»_OutboxTessageDispatching` instead of the marks.** It would make a few statements
simpler. But every existing database would have to be altered before the new build starts. An application can run its
own scripts in the work that it declares with `ExactlyOnceEndpointBuilder.OnClaimed`, but the endpoint reads this table
before that work runs.

## How it works

### Publishing

`Outbox.PublishTransactionally` gets the tevent's receivers from the peer registry. `KnownPeerMap.GetTeventReceivers`
determines both groups in one read, under one lock:

- **Bound:** every known peer whose advertisement subscribes to the tevent.
- **Held:** every required peer that isn't discovered, and isn't in the first group.

So a required peer gets a bound row if it is already known, and its stored advertisement subscribes to the tevent. If it
later returns without this subscription, the tevent is stranded with a warning, as for any other peer.

Because one map determines both groups, no publish can miss a peer at the moment when it moves from one group to the
other. For best-effort tevents, two sources must be read in the correct order to ensure this.

### Numbering

A round of `Outbox.Numbering` numbers held rows together with all other rows, in the order in which they were written.
If a held row's peer has already been discovered, because the publish and the discovery happened at the same time, the
round resolves the tevent immediately. If the peer subscribes to it, the round deletes its mark and numbers it. If the
tevent is stranded or deleted, it never gets a number.

The round reads which peers have been discovered while it holds the lock on the numbering row. After its commit, it
passes all rows that it numbered to the delivery streams, except those that are still held
(`Outbox.NumberingRoundResult.DeliverableTessages`).

**The rounds of an endpoint skip the marks only if there can't be any.** This requires that no tevents were held when
its outbox started, which it reads before its first round, and that this process has written no mark since. It isn't
enough that the endpoint requires no peer. The previous build may have required one, and stored a held row that no round
has numbered yet.

### When the peer's advertisement arrives

`DurablePeerRegistry.RecordAdvertisementAsync` does this, in this order:

1. The outbox strands the bound rows that the new advertisement no longer accepts.
2. The advertisement is stored.
3. It takes effect in `_private.KnownPeerMap`. From then on, the peer is discovered.
4. The outbox resolves the tevents that are held for the peer (`Outbox.TessageStorage.ResolveHeldTeventsAsync`). It does
   so in batches of 500, until none are left. Each batch is a transaction that first locks the numbering row.

Only then does `Routing.TessagingRouter` install the connection, and start its delivery stream.

`Outbox.HeldTeventResolution.Decide` determines what happens to a held tevent, both here and in a round:

| Does the advertisement match the tevent's type? | Result |
|---|---|
| Yes, according to the current types. | The tevent is bound, and is delivered. |
| Not according to the current types, but it could have matched according to the stored type closure. | The tevent is stranded with a warning, as a bound tevent is. |
| No, according to both. | The tevent is deleted. |

- **When a subscription could have matched according to the stored type closure:** when all parts of the subscription's
  type are in the closure. This doesn't use the current types, so it also covers a subscription that this build can't
  resolve. It is true for every subscription that did match, because such a subscription is built from types in the
  closure. It can also be true for one that didn't match. Then a tevent that nobody needs is stranded. But a tevent that
  a peer needs is never deleted because of this.
- **If the tevent's type has gained an interface since,** and the peer subscribes through it, the subscription matches
  according to the current types, and the tevent is delivered.
- **There is one case in which a tevent is deleted although the peer subscribes to it.** It requires that an interface
  has been merged into another one, that the peer runs a build from before the merge, so that it subscribes to the old
  type id, and that the publisher no longer maps the old id. Then the publisher treats the subscription as one to an
  unknown type, as it does for every other subscription. The website says how to avoid this: a publisher must map an old
  id for as long as a subscriber may use it. See [The types a publisher must
  know](https://compze.net/docs/tessaging/delivery-guarantees.html#the-types-a-publisher-must-know).
- **A deletion** uses the same order as the outbox's cleanup. It locks the tessage rows, deletes the peer's rows, and
  then deletes each tessage to which no other receiver's row refers.
- **The resolution runs for every recorded advertisement,** also for a peer that isn't required. If there can't be any
  mark, it reads nothing. If there is none for this peer, it costs one read. This read needs no lock. A mark is
  committed together with its row, so the mark of every row that a round has read is visible.

## Why held tevents are numbered immediately

The alternative is to number them when the peer is discovered. The sequence numbers would then have no gaps. But two
guarantees would no longer hold:

- **The same order for all receivers.** If two units of work overlap, two rounds may number their tessages, and the one
  that wrote its rows last may be numbered first. A receiver that is connected gets them in that order. If the required
  peer's tevents were all numbered later in one round, in write order, it would get them in the opposite order. Then two
  receivers wouldn't get the tessages that they share in the same relative order.
- **The order within the pair.** A tommand to the same peer would have to wait for its number too, and so would
  everything that is bound to the peer after it. In addition, the rows that wait for a number would use up the 500 rows
  of each round, and delay all other receivers.

Because held tevents are numbered immediately, the proofs for the numbering cover both guarantees. The disadvantage is
that a deleted tevent leaves a gap in the numbers of its pair. The numbering is designed for gaps: each delivery
declares its predecessor, which is read from the stored rows. Gaps only make delivery slower: see [what it
costs](#what-it-costs).

## Why the guarantee holds

Delivery is exactly-once and in order for each pair of endpoints. The receiver isn't involved in any of this, and the
wire protocol is the same.

### No delivery stream ever continues past a held row

If a stream delivered a tessage with a higher number than a held one, the held one could never be delivered, because the
receiver would treat it as a duplicate.

*To prove: while a stream to peer P runs, no row for P that has a number is held.*

- A round numbers a row for P as held only if it saw that P wasn't discovered, while it held the lock on the numbering
  row.
- So P was discovered after that. The resolution starts even later, and each of its transactions takes the same lock. So
  it runs after that round has committed, sees the row, and resolves it.
- The stream to P starts only when the resolution has ended.
- A round that sees that P is discovered never numbers a row for P as held. ∎

### Which rows a round passes to the running streams

A round passes the rows after it has committed. Meanwhile, a peer P that wasn't discovered when the round read this may
have been discovered, and its stream may have started. The round's rows for P are of two kinds:

- **A held row must not be passed on,** because it may have been deleted meanwhile. If it was bound instead, nothing is
  lost. Its mark was committed before the round read it. So the resolution finds the mark, takes the lock on the
  numbering row, and waits for the round to end. The stream loads its backlog after that, and finds the row with its
  number.
- **A bound row must be passed on.** If no tevents are held for P, the resolution takes no lock and waits for nothing.
  The stream can then start, and load its backlog, while the round is still running. The row has no number in the
  backlog yet, so the stream ignores it, and depends on the round to pass it on. If the round didn't, the row would wait
  for P's next connection. Meanwhile, every tessage after it would be rejected, because it declares this row as its
  predecessor. This doesn't require a required peer: it can also happen after a restart, with a peer that was already
  known. If a stream gets a row both from its backlog and from a round, it queues it only once, by its number.

If a held row is committed after the resolution has read its last batch, the row has no number yet. Its commit requests
a round, and that round sees that P is discovered, and resolves the tevent.

**If a mistake in the code violated this,** no tessage would be lost. The predecessor that a delivery declares takes
every row into account that isn't stranded, including held ones. So the receiver would reject the delivery and wait for
the held tevent, and the log would show this.

### The order

- **Within the pair:** held tevents, bound tevents and tommands for P are numbered together, in write order. The stream
  starts only when every held tevent has been bound, stranded or deleted. It then delivers the rest by number.
- **A gap never hides a tessage that the receiver has.** A held row was never sent, so the receiver can't have it. Its
  number is never assigned to another tessage, because the counter only increases.

### Crashes, restarts and other changes meanwhile

- **A crash after a publish has committed, before its round:** the row and its mark are stored. After the next start,
  the first round numbers the tevent. If the peer has been discovered by then, the round resolves it.
- **A crash during a round, or during a batch of the resolution:** the whole transaction is rolled back.
- **A crash between two batches of the resolution:** some tevents have been bound or deleted, and the others are still
  held. The advertisement had already been stored, so the peer is known after the next start. The next advertisement
  resolves the remaining ones. No stream had started.
- **The peer returns with another advertisement after such a crash:** what was bound according to the first
  advertisement matched an actual subscription. So it is stranded if the new advertisement doesn't accept it. The new
  advertisement resolves what is still held.
- **The peer is discovered, disconnects and returns while this endpoint runs:** nothing is held for it after the first
  discovery. Its bound rows wait for it.
- **A publish that began before the discovery, and commits long after it:** a round resolves it, as described above.
- **A tommand to the same peer** gets its number among the held tevents that were written before and after it, and is
  delivered in that position.
- **A required peer that was already known, and has undelivered rows with numbers:** these are delivered first, by
  number. Then follows what has been published since.
- **Tessages that are published while the endpoint stops** are still stored after the numbering has stopped, held ones
  with their marks. The next start continues from there.
- **A handover to another process:** the old process ends its units of work and its streams before it releases the
  endpoint. The new process starts with everything stored, and no peer discovered.
- **Two processes of the endpoint at the same time,** which the process lock prevents: the new process could number a
  row as held while the old one still delivers to that peer. The predecessor rule described above would then stop the
  old process's stream at that row, and nothing would be lost.

### SQL Server's scans

At read committed, SQL Server reads without a snapshot, so a scan can miss a row that is committed while it runs:

- **The marks of a round's rows** are read in a statement after the one that reads the rows. A mark is committed
  together with its row, so it is found.
- **The batches of the resolution:** the proof requires that they find every mark whose row a round has numbered. Such a
  mark was committed before that round, and so before the statement of the batch began, and it never moves within the
  index. If a mark is missed, its row has no number yet, and the round that numbers the row resolves it.

### The assertion at the first discovery

`Outbox.PeerLifecycleObserver.PeerDiscoveredAsync` asserts that nothing is *bound* to a peer that the endpoint has never
discovered. What is stored for such a peer is held. The assertion detects a tommand or tevent that was bound to an
unknown endpoint, and a held tevent that was stored without its mark. A crash can't make it fail incorrectly, because
the advertisement is stored before any held tevent is bound because of it.

## Special cases

### A required peer that is also unqueued

`EndpointBuilder.DoNotQueueTeventsFor` applies only to best-effort tevents. So an exactly-once endpoint can declare a
peer with both, and the outbox then holds exactly-once tevents for it as for any other required peer.
`BestEffortDelivery.BestEffortTeventQueues` then has no queue that waits for the peer's discovery, but only the one that
accepts tevents while the peer is connected. A best-effort endpoint can't declare a peer with both, because requiring
the peer would have no effect.

### The declaration changes between builds

- **A peer that was only known before is now required:** from the first start of the new build, tevents are also held
  for it. What was already bound to it stays bound.
- **A peer for which tevents are held is no longer required:** no more tevents are held for it. Those that are held stay
  stored, and are resolved when its next advertisement arrives. At each start, the endpoint logs that they exist.

### A required peer that never starts

The tevents that are held for it accumulate without a limit, as they do for a known subscriber that is down. Publishing
never fails because of it. `Outbox.HeldTeventLog` and `Outbox.HeldTeventResolution.Log` log this:

- **At the start,** for each required peer: that exactly-once tevents are held for it until it is discovered, and how
  many are already held.
- **A warning when 1,000 tevents are held for a peer, and at each tenfold increase,** with the peer and the number.
- **At the discovery:** how many of the held tevents the peer subscribes to, and how many were deleted.

The website contains the SQL that lists held tevents, and that deletes those for one peer: see [Tevents held for a
required endpoint](https://compze.net/docs/tessaging/administration.html#tevents-held-for-a-required-endpoint). The
administration API doesn't show them. The numbers belong to the planned [work
counts](TODO/tessaging-administration-bus.md#increments) of the administration bus, which should include held tevents.

### The type of a held tevent has changed in the next build

- **The type has been removed:** the endpoint doesn't start, as for any other tessage that it hasn't sent yet.
  `RemovedTypes.RemovedTypesGuard` counts held tevents too, and says how many there are. The SQL that it gives deletes
  them and their marks. Magnus decided on 2026-12-24 that there is no exception for held tevents, because a tevent that
  the peer needs could be lost.
- **The type no longer has an interface, or the endpoint no longer maps it:** the stored type closure still contains the
  interface. If the peer subscribes through it, the tevent is stranded, and not deleted. If the peer doesn't, this has
  no effect.

A migration of the serialized data in the database requires that every stored type is mapped, also the types of held
tevents.

### The first advertisement decides

The peer's first advertisement since the publisher started determines which of the held tevents it gets. For example,
Shop restarts while the old build of Billing is still running. A moment later, the new build of Billing starts, which
has more subscriptions. Shop has already discovered the old build. So the tevents published until then to which only the
new build subscribes have been deleted, because the old build never subscribed to them. After the discovery, a new
subscription applies from the moment when Shop receives it.

## What it costs

| | Each publish of an exactly-once tevent | Other costs |
|---|---|---|
| **No peer is required, and no tevents are held from before** | Nothing. An empty list in memory is checked, and the SQL is the same. | One read of an empty table at the start. |
| **A required peer hasn't been discovered yet** | Two more rows for each such peer: its dispatching row, and its mark. Also, a tevent to which no known peer subscribes is stored and numbered, which it otherwise isn't. | |
| **All required peers have been discovered** | Nothing. | Each round looks up the marks of the rows that it numbers, in a table that is empty or almost empty. |

- **At the discovery,** there is one transaction for each 500 held tevents.
- **The first deliveries after it are slower if many tevents were deleted.** A gap ends a batch, so tevents with gaps
  between them are sent one at a time. In three measurements, 300 tevents took 380 to 640 ms with a gap after each of
  them, and 150 to 230 ms without gaps. This was on PostgreSQL in a test pool, over named pipes on one machine. If
  commits wait for a disk, the difference is larger. If this ever matters, a request could read the predecessors of its
  whole batch from the stored rows, and contain tessages from both sides of a gap.

## Tessages in flight, in tests

Held tevents don't count as in flight. Neither do tessages that are bound to a known peer that is down. So a
`Testing.TestingEndpointHost` never waits for a required peer that never starts.

From the moment when the recording of the peer begins, everything is counted without interruption: first the
installation of the connection, then the loading of the stream's backlog, and then each tessage in the stream. A
specification that needs the discovery itself awaits `TestingEndpointHost.AwaitEndpointsHaveDiscoveredEachOtherAsync`.

## Where it is specified

- **Through the public API, on every database engine:** `ExactlyOnce.RequiredPeers` in Compze.Tessaging.Specifications.
  This includes crashes: a database command that fails stops the publisher, and leaves the database in the state in
  which a crash at that point would leave it.
- **An existing database:**
  `ProductionSchemaCreation.Given_an_exactly_once_endpoint_restarted_on_a_domain_database_with_the_tables_of_0_111_0_alpha`
  in Compze.Tessaging.IntegrationSpecifications.
- **With the outbox's internals:** `InternalSpecifications.When_a_numbering_round_numbers_a_tessage_for_a_peer` and
  `InternalSpecifications.The_type_closure_stored_with_a_held_tevent`.
- **Not specified, because they can't be produced:** two processes of one endpoint at the same time, which the process
  lock prevents, and a stream that reaches a held row, which the proof above excludes.
