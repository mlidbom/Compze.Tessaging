# How the outbox numbers each pair's tessages

A unit of work writes its outbox rows without a sequence number, and takes no lock for them. The outbox then numbers the
committed rows, in rounds, in the order in which they were written. Each delivery stream delivers its own rows in the
order of these numbers. So a unit of work never holds anything that the commit of another one waits for. Units of work
that publish to the same receiver can commit at the same time, and the database can group their waits for the disk.

In the code, `Outbox.UnitOfWorkBatch` writes the rows, `Outbox.Numbering` runs the rounds, and
`Outbox.ITessageStorage.NumberCommittedTessagesAsync` executes one round.

- **The guarantee:**
  - *Exactly once.* When a tessage has been delivered with a sequence number, that number never belongs to another
    tessage.
  - *In order.* The tessages of a unit of work come after those of every unit of work that committed before it wrote its
    own rows. So they come after everything that it could have seen.
  - *The same order for all receivers.* If two receivers both get two tessages, they get them in the same relative
    order.
  - *No row is skipped.* A row that is committed late has no number until the outbox assigns one, which is higher than
    all numbers assigned before.
- **What isn't guaranteed:** delivery in exactly the order in which the units of work were committed in the sender's
  database. If two units of work commit at the same time, so that neither could see the other's changes, their tessages
  can be delivered in either order.

## How it works

### A unit of work writes its rows without a number

- It inserts one row for the tessage, and one dispatching row for each receiver. The sequence number of a dispatching
  row is null. The unit of work doesn't use the counters.
- Every database engine generates an id for the tessage's row when the row is inserted. This id shows the order in which
  the rows were written. Below, it is called the *write order*. The tessages of a unit of work are written in the order
  in which it published and sent them.
- After the commit, its commit callback requests a round from the outbox's numbering.

### The outbox numbers the committed rows

Each round is one transaction with these steps:

1. It locks the outbox's numbering row. So rounds run one after another, both in this process and in any other process
   of the endpoint.
2. It reads the *upper bound*. This is the highest write order among all committed rows that have no number and aren't
   stranded, for all receivers.
3. In a separate statement, it reads the rows without a number whose write order is at most the upper bound. They are
   ordered by write order, and the rows of one tessage by their receivers. It reads up to 500 rows, but always either
   all rows of a tessage or none. If more rows remain, another round follows immediately.
4. It gives each row the next number of its receiver's stream, starting from the counter row of that pair of sender and
   receiver. It then updates the counters. Only rounds lock the counter rows.
5. It commits.

After the commit, it passes the numbered rows to the current delivery streams, each row to the stream for its receiver.
A stream delivers only rows that have a number, the lowest number first. It has one exchange in flight at a time, with
one tessage or a batch of them. Each delivery declares its predecessor, which is read from the stored rows.

A round runs in two cases:

- **When a unit of work that wrote rows has committed.** Its commit callback requests the round.
- **When a stream starts,** for the rows that earlier processes of the endpoint left without a number. The stream
  registers with the numbering first, and then loads its backlog, which is the rows that have a number and haven't been
  received. So it misses no row: a row that was numbered before the registration is in the backlog. A row that it gets
  in both ways is queued once, by its number.

A commit callback sets a flag, which the next round clears before it reads the upper bound. So a row whose callback runs
after a round has begun gets another round. There is no timer and no polling. Every committed row gets its number at the
latest in the round that its own commit callback requests, or after the next start.

**Why the outbox numbers the rows, and not each stream.** Assume that each stream numbered its own rows when it was
ready to send them, and that two units of work commit at the same time. One receiver's stream could then number the rows
of the first unit of work before the second one had committed. Another receiver's stream, a moment later, could find
both committed, and number them in the opposite order. The two receivers would get the two units of work in opposite
orders. With one sequence of rounds for the whole outbox, all receivers get the same relative order.

## Why the guarantee holds

This section shows, for each pair of sender and receiver, that delivery is exactly-once and in order.

### The order within a stream

1. **Within a unit of work, the tessages are in the order in which they were published and sent.** Their rows are
   written in this order, so their write orders increase, and they are committed together.
2. **If unit of work A committed before unit of work B wrote its rows, A's tessages come before B's.** So B's tessages
   come after those of every unit of work whose changes B saw. The reason is that a unit of work writes its rows only
   when its own work is done: while it prepares to commit, or in the asynchronous step just before that. Publishing or
   sending after that throws an exception. So everything on which its tessages could depend was read before.
3. **If two units of work overlap, their tessages can come in either order.** They overlap if each wrote its rows before
   the other had committed. So neither could have seen the other's changes.
4. **All receivers get the tessages that they share in the same relative order.** Rounds run one after another, and each
   round assigns the numbers in write order. One round numbers all rows of a tessage. So two tessages that were numbered
   in the same round are in write order in every stream. If they were numbered in different rounds, the one from the
   earlier round comes first in every stream. This is why a round never numbers only some of a tessage's rows. If it
   did, the next round could first number a tessage that was written earlier and was committed meanwhile, and two
   receivers could get the two tessages in opposite orders.

**Proof of 2.** Write orders increase as rows are inserted ([see
below](#what-determines-the-order-the-write-order-on-each-engine)). A's rows were inserted before A committed, and so
before B's rows. So A's write orders are lower than B's. Consider the round that numbers B's rows:

- B's rows were among the rows that the round read in step 3, so their write order is at most the upper bound.
- The upper bound is the write order of a row that step 2 read. So that row was inserted before step 2 ended.
- That row's write order is at least as high as B's. So it was assigned at the same time as B's or later, and therefore
  after A had committed.
- So A committed before step 2 ended, and before step 3 began. At the isolation level read committed, step 3 sees every
  row that was committed before it began, on every engine.
- So A's rows were either numbered in an earlier round, or they are among the rows that step 3 read. There, they come
  before B's in write order, and get lower numbers. ∎

**The guarantee, stated precisely:** a receiver gets a tessage after every tessage that its sender had committed before
the tessage's unit of work wrote its rows, and after those that this unit of work had published or sent before it. This
isn't the same as "in the order of the commits".

**What a receiver can rely on:** a tessage never arrives before anything that its sender saw before it sent the tessage.
If a sender awaits one unit of work before it starts the next, their tessages are delivered in that order. Only for
units of work that overlap does the outbox choose the order, and it can differ from the order of their commits.

This difference is visible only to someone who read the sender's database between the two commits. The sender's own
local observers (`ILocalTessagingEngineBuilder.ObserveTevents`) are such a case. They get tevents in the order in which
the units of work got their places in the observation queues, while they prepared to commit. But two overlapping units
of work can't depend on each other. And if two write the same taggregate, the concurrency check of the taggregate store
ensures that they run one after the other. Magnus judged this to be the same guarantee in substance.

### No row is skipped

A row has no number until a round assigns one, and a round reads all committed rows without a number, up to its upper
bound. Assume that a unit of work commits late, after the outbox has numbered and even delivered rows that were written
after its rows. The next round then numbers its rows after them, and they are delivered after them. According to 3
above, this order is valid. The late unit of work and those units of work overlapped. Otherwise, the round that numbered
their rows would have seen the late rows too.

### Exactly once

The receiver compares the predecessor that a delivery declares with its high-water mark, the number of the last tessage
that it admitted. If they are equal, it admits the tessage. If the tessage's number is at or below the mark, it
acknowledges the tessage as a duplicate. Otherwise, it rejects the tessage. This requires that a number always belongs
to the same tessage. So **a number must be stored durably before the tessage is sent.** A round commits before it passes
the numbered rows to the streams, and a unique index covers the numbers of each pair. Assume that a number had been
delivered and was then lost, because the sender crashed before the round committed. The next round could assign it to
another tessage, and the receiver would discard that tessage as a duplicate.

- **Rounds can't interfere with each other.** Only rounds increase the counters, and each round first locks the outbox's
  numbering row. So two rounds run one after the other, also when two processes of an endpoint overlap during a
  handover. Each reads the rows after it has the lock, so it numbers only what the other has left. A round locks the
  counters of the pairs only while it holds the numbering row, so rounds never deadlock.
- **On every engine, the statements must read the rows after the lock is held.** If a statement reads from a snapshot
  that was taken before that, it may not see the numbers that the previous holder of the lock assigned. It would then
  number the same rows again, and a tessage would be delivered with two numbers. A prototype had this defect on
  PostgreSQL. It tried to take the lock (`SKIP LOCKED`) in the same statement that numbered the rows, and the snapshot
  of a statement is taken when it starts. If the previous holder committed after that, the statement got the lock, but
  didn't see the new numbers. The unique index on tessage ids in the receiver's inbox rejected the second copy, and the
  receiver stopped with an error. So on every engine, a separate statement takes the lock, and each later statement
  reads the current committed state.
- **Stranded rows.** A row is stranded when the receiver's new advertisement no longer accepts its type, whether it has
  a number or not. A round skips stranded rows. So a row that is stranded before it is numbered never gets a number, and
  leaves no gap. A row that is stranded after it was numbered leaves a gap, and the declared predecessor of the next
  tessage is the row before the gap. If a round and the stranding of the same row coincide, one waits for the other's
  lock on the row, and the result is one of these two. The code that strands reads all undelivered rows for the
  receiver, with or without a number.
- **The outbox's cleanup deletes received rows, but keeps the one that is needed as a predecessor.** This is the last
  received row before the first row that must still be delivered. A stranded row isn't delivered any more. As long as it
  hasn't been received, it is never a declared predecessor. So the cleanup continues past stranded rows, but never
  deletes one. The receiver may actually have admitted a stranded tessage. It reports this when it rejects the next
  delivery, and then the row is there, and can be marked as received.
- **A rejection contains the receiver's high-water mark.** A number that the receiver has admitted is stored durably at
  the sender. So the sender's rows and the receiver's mark can differ only in two cases: the sender hasn't recorded that
  a tessage was received, or someone has deleted rows from the outbox.
- **Deleted rows.** If someone deletes a row, it leaves a gap, like a stranded row, and the declared predecessor is the
  row before the gap. The number of the deleted row is never assigned to another tessage, because the counter row still
  includes it. If the receiver had admitted the tessage, and its acknowledgement was lost, the receiver's mark is higher
  than the declared predecessor. The sender then continues from the mark: see
  [Ordering](tevent-delivery-model.md#ordering).

### Crashes, handovers and lost acknowledgements

- **A crash after a unit of work has committed, before its rows are numbered:** the rows are stored without a number.
  After the endpoint's next start, the first stream that starts causes a round, which numbers them.
- **A crash during a round:** the whole round is rolled back. It hadn't passed any row to a stream yet.
- **A crash after a round has committed, before the delivery:** the rows have numbers and haven't been received. After
  the next start, they are in the backlog, and are delivered in the order of their numbers.
- **A crash after the receiver has admitted tessages, before the sender has marked them as received:** they are
  delivered again from the backlog, and the receiver acknowledges them as duplicates.
- **A lost acknowledgement:** the next delivery contains the tessages again. The receiver acknowledges those that it had
  admitted as duplicates.
- **A handover to another process:** the old process ends its units of work and its streams before it releases the
  endpoint's process lock. In the new process, the first stream that starts causes a round, which numbers the rows that
  the old process left without a number.
- **A connection that is replaced while its old stream still sends:** the new stream registers with the numbering, and
  loads the backlog. The backlog contains everything that the old stream didn't deliver. The receiver handles the
  deliveries of both streams by its rule.
- **A tommand that is bound to its receiver:** its dispatching row contains that receiver, and its number belongs only
  to that receiver's stream. The stream delivers it when that receiver connects again. Another endpoint never gets it.
- **Tessages that an endpoint sends to itself,** which are deferred tommands and tevents scheduled with
  `IUnitOfWorkTeventPublisher.PublishAt`, don't use the outbox. Their order comes from a lock on the admission row in
  the endpoint's own inbox. So units of work that send such tessages still wait for each other's commits, as a `todo:`
  comment at `Coordinator.SelfSendAdmission` says.

**The round that a commit callback requests always sees the committed rows.** So every committed row is numbered soon,
without a timer. The reason depends on the engine:

- **On MySQL and PostgreSQL,** Compze's database transaction makes the decision for the whole transaction, by committing
  in a single phase before any other participant is notified of the outcome. This is implemented by
  `DatabaseTransactionAsTheDecision`, in Compze.Infrastructure, which makes every distributed transaction roll back. So
  the commit callback of a unit of work runs after its rows have been committed.
- **On SQL Server,** SqlClient's own enlistment works in the same way, unless the application allows distributed
  transactions and a transaction becomes distributed. Then the callback can run while the database still waits for the
  second phase, and holds the locks on the rows. The round reads its upper bound with a locking read
  (`READCOMMITTEDLOCK`), also if the database uses snapshots for read committed. This read waits for each locked row
  among those without a number. The rows were inserted before the callback ran, and so before the round began. So the
  read finds them, and waits until they are committed.

## How a round finds the committed rows without a number

### What determines the order: the write order, on each engine

The proof above requires that write orders increase across transactions as rows are inserted. The generated id of the
tessage's row has this property on each engine:

- **MySQL:** an `AUTO_INCREMENT` column. In InnoDB's interleaved lock mode, which is the default since version 8.0, its
  values are unique and increase monotonically across concurrent inserts, according to the manual.
- **PostgreSQL:** an identity column. Its sequence has a cache of 1, which is the default. So `nextval` returns
  increasing values across sessions, according to the manual. A larger cache would break this.
- **SQL Server:** an `IDENTITY` column. Its values are assigned in memory, under a spinlock, as rows are inserted. The
  documentation guarantees only that the values are unique, and not that they increase across transactions. A
  `rowversion` column on the tessage's row, which is never updated, is documented as an increasing counter. With such a
  column, the order would have a documented basis.

On none of them is this the order of the commits. A row can become visible after rows with higher ids. That is why a
round first reads an upper bound, and doesn't number rows above it.

### What the reads see

- **MySQL and PostgreSQL,** at read committed, read each statement from a snapshot that is taken when it starts. It sees
  every row that was committed before, and none that was committed later.
- **SQL Server,** at read committed, reads without a snapshot, unless `READ_COMMITTED_SNAPSHOT` is on in the database. A
  scan can pass a position before a row is inserted there, and then see a row that was inserted later. The order still
  holds, because the upper bound is read first, in a separate statement. Both reads take locks (`READCOMMITTEDLOCK`),
  whatever the setting of the database, so that they wait for a row whose commit is still undecided, as described above.
- **A read must return all rows of a tessage or none,** because all receivers get the same order only then. A read from
  a snapshot does this. On SQL Server, a scan of the unnumbered rows alone doesn't. It can pass the position of one row
  of a tessage, find another one, wait for its commit, and return it without the first one. This happened every time if
  the same tessage had been written and rolled back before, and never otherwise. So there, one statement first scans for
  the tessages, and then seeks all rows of each tessage that it found. If the scan returned a row of a tessage, the
  tessage has been committed, and the seek comes after that. This costs no more than the scan alone.
  `InternalSpecifications.When_a_numbering_round_reads_the_rows_of_a_tessage_as_they_commit` specifies it.
- **The numbers of a pair have a unique index.** On MySQL and PostgreSQL, it can contain many nulls. On SQL Server, a
  unique constraint can contain only one null. So there, it is a unique index with a filter for rows that have a number.

### Gaps

- **A row that is written and not yet committed** is invisible to the round. If its write order is below the upper
  bound, its unit of work overlapped those of the rows that are numbered now. It gets a later number when it is
  committed.
- **A row that is rolled back** leaves nothing. There is a gap in the write orders, but not in the sequence numbers.
- **The sequence numbers have gaps only where a row was stranded or deleted after it had been numbered.** The declared
  predecessor is then the row before the gap.

### What it costs per tessage

- **For the unit of work,** it saves one or two statements for each receiver: it doesn't update a counter and, on MySQL,
  doesn't read the counter after the update. And there is no lock to wait for.
- **For the outbox, each round** takes the lock of the numbering row, makes the two reads, locks and updates each
  receiver's counter, updates each row that it numbers, and commits once. The reads find the rows without a number
  through a separate index, and join each to its tessage's row for the write order. So the work is proportional to the
  number of rows. Under load, a round numbers everything that was committed during the previous one. So many tessages
  share its commit, and it runs at the same time as the deliveries.
- **For a tessage that is published when nothing else is happening,** there is one more commit at the sender before it
  is sent. On MySQL, if commits wait for the disk, this adds one wait for the disk to its latency.
