# What Tessaging stores in the domain database

This document describes the storage of Tessaging: to whom the database belongs, which tables Tessaging creates in it,
how the storage of one endpoint is separated from that of others, how only one process at a time runs an endpoint, and
how the tables are created. Read [Tessaging](tessaging.md) first. It explains the reasons for this structure: the
consistency model, and what domains, endpoints and processes are.

## The database belongs to the domain; endpoints join it

An exactly-once endpoint declares the **domain database that it joins**, with `MsSqlDomainDatabase(...)`,
`MySqlDomainDatabase(...)` or `PgSqlDomainDatabase(...)`. It never has a database of its own. The domain's aggregates,
query models and stores are in the domain database. The endpoint's tables must be in the same database, because its
transactions change both. The rows of an outgoing tessage are committed in the transaction of the unit of work that
sends it. The deletion of a handled tessage's inbox row is committed in the transaction of the unit of work that handles
it.

The endpoint declares this through `ExactlyOnceEndpointBuilder.ConfigurePersistence`. `PgSqlDomainDatabase(...)`
registers the connection pool. `PgSqlTessagingSqlLayer()` registers the type id interner, the process locks of the
database, and Tessaging's SQL layers: the inbox, the outbox, the durable peer registry and the endpoint catalog. Each
SQL layer also registers the SQL that creates its tables. For SQL Server and MySQL, the corresponding methods begin with
`MsSql` and `MySql`.

Any number of endpoints can join a domain database. A best-effort endpoint has no database, and nothing in this document
applies to it.

## Each endpoint has its own tables, with a prefix

`SqlLayer.EndpointTableSet` defines the names of the ten tables of an endpoint. Each begins with the name of the
endpoint:

| Table | Contents |
|---|---|
| `«Name»_InboxTessages` | The tessages that the inbox has admitted and that must still be handled, and those that are marked failed. Each row contains the tessage's identity, its position in the delivery stream, its body, its status, and how its handling failed. For a tommand of a nontransactional handler, it also contains the current handling attempt: its number, its phase, the generation of the tommand runner that started it, and when a delayed retry is due. The unit of work that handles a tessage deletes its row. |
| `«Name»_TommandRunnerOwnership` | One row that shows which process may run the endpoint's nontransactional tommand handlers. It contains the id of the store, and the generation of the current runner. See [the tommand runner](#the-tommand-runner). |
| `«Name»_InboxDeliveryStreamAdmissions` | The high-water mark for each sender. The inbox admits a tessage only if the mark equals the predecessor that the tessage declares. |
| `«Name»_OutboxTessages` | The sent tessages to which the dispatching row of a receiver still refers. A tessage without a receiver, such as a tevent to which no peer subscribes, has no row. |
| `«Name»_OutboxTessageDispatching` | One row for each tessage and receiver. It contains `DeliveryStreamSequenceNumber`, which is null until the outbox's numbering assigns it, whether the receiver has received the tessage, and `IsStranded`. The outbox's cleanup runs at most once a second. For each receiver, it deletes the received rows that no tessage can declare as its predecessor any more. So the last received row before the first undelivered one stays. A stranded row stays too, but the cleanup continues past it. |
| `«Name»_OutboxDeliveryStreamCounters` | The last assigned sequence number for each receiver. A round of the outbox's numbering increases it when it assigns numbers to the committed rows for that receiver. One additional row, with an id that no receiver has, is the lock that ensures that the rounds run one after another. |
| `«Name»_OutboxHeldTevents` | One row for each tevent that is held for a required peer, in addition to the tevent's ordinary rows. It exists until the peer's advertisement determines whether the peer gets the tevent. See [holding exactly-once tevents for required peers](holding-exactly-once-tevents-for-required-peers.md). |
| `«Name»_OutboxHeldTeventTypeClosures` | The types through which a subscription could match the type of a held tevent when it was published. There is one row for each type id in a type closure. |
| `«Name»_Peers` | The identity of each known peer. |
| `«Name»_PeerHandledTessageTypes` | The advertisement of each known peer, with one row for each type. |

In a database of a test pool, the prefix is `E` and a number that the pooled database assigns to the endpoint
(`EndpointTableSet.FromNumber`).

**The name of an exactly-once endpoint is limited, because it is a part of identifiers.** It must be a letter followed
by letters, digits or underscores, with at most **28 characters**. If a name doesn't comply, building the endpoint
throws an exception (`EndpointTableSet.AssertValidTablePrefix`). It is never changed silently, because the endpoint
would then use other tables than expected.

The limit of 28 characters comes from the longest identifiers that the SQL layers create from the name:

| Engine | Maximum length of an identifier | Longest identifier, with `«Name»` as an empty string | Length | Remaining for the name |
|---|---|---|---|---|
| PostgreSQL | 63 bytes | `IX_«Name»_OutboxTessages_Unique_TessageId` | 35 | 28 |
| MySQL | 64 characters | the same | 35 | 29 |
| SQL Server | 128 characters | `FK_«Name»_OutboxTessageDispatching_TessageId` | 38 | 90 |

If you add a longer identifier, calculate the limit again. PostgreSQL also generates the names of primary and foreign
keys that have no explicit name. Some of these would be longer, such as
`«Name»_OutboxTessageDispatching_TessageId_fkey`. They don't matter, because PostgreSQL shortens the names that it
generates. It also shortens a name in our SQL that is too long, with only a notice.

Creating an endpoint requires only the right to create tables, on every engine. The endpoint needs this right anyway to
create its tables at its start. So a new endpoint needs only a few lines of code, and no additional administration. To
remove the storage of an endpoint, its tables must be dropped, and its row in the catalog deleted, which isn't allowed
while its process lock is held. There is no operation that does this yet: see the todo comment at
`ITessagingSqlLayer.IEndpointCatalogSqlLayer`.

## The tables of the domain have no prefix

The **type id interner**, the **tevent store**, the **document db** and the **endpoint catalog** have no prefix. They
contain the domain's data, and all endpoints that join the database share them. So if two endpoints in a domain database
use the same tevent store, this is intended. The table of the **memory image state store** has no prefix either, because
a domain database has at most one such store.

Because the interner is in the domain database, all endpoints that join it use the same interned type ids.

## The endpoint catalog

`EndpointCatalog` is the only table of Tessaging that all endpoints in a domain database share. It contains one row for
each endpoint, with the columns `EndpointName`, which is the primary key, `EndpointId`, which is unique, and
`CreatedUtc`. `ITessagingSqlLayer.IEndpointCatalogSqlLayer` accesses it, and each engine has an implementation. The
catalog ensures the following:

- **A name belongs to only one endpoint.** If an endpoint starts with a name that belongs to another `EndpointId`, its
  start immediately throws an exception.
- **An `EndpointId` never gets another name.** If an endpoint starts with a new name, its start immediately throws an
  exception. To rename an endpoint, its old storage must be removed.
- **Only one process at a time runs an endpoint,** by means of the process lock.

The catalog also lists all endpoints in the database (`IEndpointCatalogSqlLayer.GetEntriesAsync`). A migration of the
database's serialized data uses this list to find the inbox and the outbox of each endpoint.

## The process lock

An endpoint runs in one process at a time. A **process lock** ensures this (`EndpointCatalog.EndpointProcessLock`). It
is held by a live process, and never expires. It is one of the process locks of the domain database
(`ProcessLocks.IDatabaseProcessLocks`, in Compze.Internals.Sql.Common), and its name contains the endpoint's name. The
database package of each engine, such as Compze.Internals.Sql.MicrosoftSql, implements these locks. The memory image
state store uses another one for its table.

**Why the lock isn't a lease that a process must renew:** no timeout can distinguish a process that has crashed from one
that is only paused. With an earlier design that used a lease, a live process under high load lost its lease, and the
endpoint then ran in two processes.

- **The endpoint takes the lock at the beginning of its listening phase.** Before that, it only creates the shared
  tables if they don't exist, and registers itself in the catalog. So if it doesn't get the lock, it hasn't started
  anything that would have to be stopped.
- **It is a lock of a database session, on a connection that is used only for this:** `sp_getapplock` with a session as
  the owner on SQL Server, `pg_try_advisory_lock` on PostgreSQL, and `GET_LOCK` on MySQL. It exists as long as the
  session. When a process crashes, the server releases the lock as soon as it detects that the connection has ended. So
  the endpoint's next process can take it **without a wait and without manual cleanup**. A live process can't lose the
  lock because of a pause, such as high load, a debugger or a machine that sleeps.
- **If another process holds the lock, the start immediately throws** an
  `Exceptions.EndpointAlreadyRunningInAnotherProcessException`, which names that process. The lock proves that the other
  process is running, so waiting wouldn't help. An endpoint that [hands over between
  processes](#handover-between-processes) requests the lock instead.
- **The session is kept alive by a query every 30 seconds** (`ProcessLocks.DatabaseProcessLockSession`), so that no
  infrastructure closes it because it is idle. If this query fails, the process can't reach the domain database, and may
  have lost the lock. This is the only way in which a live process can lose it. It is a fatal failure
  (`EndpointCatalog.EndpointProcessLockSessionLostException`), and the endpoint stops immediately.
- **The process that takes the lock is recorded** in the table `DatabaseProcessLockHolder`: what it uses the lock for,
  the process, its machine, and since when. This record is only for messages and administration. The lock alone decides.
  So the record of a crashed process blocks nothing.
- **The lock is released when the endpoint is disposed,** after its container has been disposed
  (`Endpoint.DisposeContainerAndReleaseProcessLockOnceAsync`). Before that, the stop rejects units of work that would
  begin to publish or send. It waits for those that have begun, and for the observers. So no outbox row is written after
  the endpoint's next process has loaded its backlog. If the stop can't wait for all work that writes to the database,
  the lock is held until the process ends.
- **Work on the catalog and the lock never runs in an ambient transaction.** It is independent of any business
  transaction. No clocks have to be synchronized, because nothing about the lock is a time.

### Handover between processes

With `ExactlyOnceEndpointBuilder.EnableProcessHandover`, a new process can take over an endpoint from the process that
runs it. The website describes this for users, in [Handing over to a new
process](https://compze.net/docs/tessaging/endpoints.html#handing-over-to-a-new-process).

**The endpoint hands over, not the stores in its container** (Magnus, 2026-12-10). The endpoint is what is replaced, its
process lock already ensures that only one process runs it, and everything else that must be released is in its
container.

1. **The new process requests the endpoint.** For this, it takes a second process lock, the *handover request lock*, and
   holds it while it waits for the endpoint's lock (`IDatabaseProcessLocks.TryTakeWithHandoverAsync`). The request is a
   lock, so it ends together with the database session of the process that makes it, and works between machines. Only
   one process at a time can make a request.
2. **The running endpoint finds the request.** It polls every 500 ms, with a statement that takes no lock
   (`IDatabaseProcessLocks.FindHandoverRequesterAsync`, which uses `APPLOCK_TEST` on SQL Server, `pg_locks` on
   PostgreSQL and `IS_USED_LOCK` on MySQL). It then runs its `ExactlyOnceEndpointBuilder.OnHandoverRequested` work,
   while the endpoint still runs normally. Meanwhile, it continues to poll. If the request ends, it cancels the token of
   this work. So the timeout of the new process also limits the work, and the running process needs no timeout for it.
   If the endpoint is still starting, its start is interrupted instead, and the work doesn't run.
3. **The endpoint then always stops,** even if the request has ended or the work has thrown an exception. The
   application's own work may be partly stopped by then, so the endpoint can't continue to run.
4. **After the phases of the stop, the endpoint disposes its container, and then releases the process lock**
   (`ExactlyOnceEndpoint.HandOverAsync`). This has its own time limit of two minutes
   (`LocalTessagingEngine.StopOperation.HandoverTimeout`), in addition to the 30 seconds of the stop, because the
   disposal of a store waits for its writes. If the stop is forced, the limit is the five seconds that every forced stop
   has. If the limit is exceeded, `IEndpoint.Stopped` reports this. The lock is still released only when the disposal
   has ended.
5. **The new process gets the endpoint's lock.** It then releases its request lock with a separate statement, before it
   starts to run the endpoint. Otherwise, it could find its own request.

**Every stop leaves the lock to the disposal,** not only the stop of a handover (Magnus, 2026-12-10). Otherwise, a new
process could claim a stopped endpoint while its old container still holds something, such as the table of a memory
image state store.

**Delivery stays exactly-once and in order.** The old process has completed its stop, with every write that it can still
make, before the new process gets the lock. By then, each handling attempt has been committed or rolled back. So the new
process finds every unhandled tessage in the inbox, in order. If the stop can't wait for all work that writes to the
database, the container isn't disposed for the handover, and the lock is held until the process ends.

**The worst result of a handover is that the endpoint isn't available for some time.** If the new process crashes after
its request has been found, no process runs the endpoint until it is started again. If two new processes start at the
same time, one can take the endpoint from the other once.

## The tommand runner

Nontransactional handlers of at-least-once tommands run outside any transaction. So the database can't show whether a
handling attempt of an earlier process has ended. The process lock isn't enough to ensure it either, because its session
can be lost while a handler still runs. Two things ensure that a new process never starts a handling attempt while the
old process may still be running one (`AtLeastOnce.TommandRunnerOwnership`):

- **A lock of the operating system,** on a file. The process holds it until all its handling attempts have ended, or
  until the process ends. A new process waits for it without a time limit, because no amount of time proves that a
  handler has ended.
- **A generation, in the table `«Name»_TommandRunnerOwnership`.** Each start stores a new generation. A normal stop
  clears it when all handling attempts have ended. It prevents an old process from writing to the database. It can't
  prevent it from acting outside the database, so the lock of the operating system is needed too. If a start finds a
  generation from another machine, or from another folder of lock files, it throws an exception, because its own lock
  file then proves nothing about that process.

**Each step of a handling attempt is a short transaction** (`AtLeastOnce.TommandExecutionJournal`). The steps are the
claim, recording a failure, the decision to retry, and the completion. Each first locks the ownership row and checks the
generation, and then locks the tommand's inbox row.

- **The lock on the ownership row is shared:** `FOR SHARE`, or `HOLDLOCK` on SQL Server. The completion also runs the
  endpoint's own handlers for the tessages in the result. With an exclusive lock, every step of every other tommand
  would wait for those handlers, and use a pooled connection meanwhile. Only the opening and the closing of the runner
  lock the row for an update. So a new generation waits until all current steps have ended. No step ever changes a
  shared lock to an exclusive one, which could cause a deadlock.
- **If the confirmation of a commit is lost,** the step reads the tommand's state again, under the same locks, to
  determine whether it was committed. If it wasn't, the step is repeated once. If that fails too, the endpoint stops,
  and its next start continues from the stored state.

## Creating the tables

Each SQL layer registers the SQL that creates its tables, through the `…SchemaContribution` methods of its engine. All
these statements run in one batch before the database is first used, outside any ambient transaction, and so before a
business transaction takes a lock.

Several endpoints that join a new domain database can create the shared tables at the same time, from one process,
because a host starts its endpoints in parallel, or from several. An `IF NOT EXISTS` doesn't make this safe. So the
batch runs while a lock of the database server is held: `sp_getapplock` on SQL Server, `pg_advisory_lock` on PostgreSQL,
and `GET_LOCK` on MySQL. These locks belong to a session. So the lock and the batch use the same connection, which isn't
from the pool. Its session is ended afterwards, which releases the lock even if the batch failed
(`ProcessLocks.SessionScopedLock<TConnection>` in Compze.Internals.Sql.Common). This is safe across connections and
processes.

## Differences between the engines

- **Times:** SQL Server uses `datetime2`, PostgreSQL `timestamptz`, and MySQL `datetime(6)`, because `datetime` has a
  precision of only one second. An exception on MySQL is `LastAttemptTime` in `«Name»_OutboxTessageDispatching`, which
  is a `datetime`. All engines return times as UTC.
- **Inserting an endpoint into the catalog, when several processes may do it at the same time:** SQL Server uses
  `WITH (UPDLOCK, HOLDLOCK)`. PostgreSQL uses `ON CONFLICT (EndpointName) DO NOTHING`. MySQL uses `INSERT IGNORE`, which
  also ignores other errors, so the endpoint first reads whether its id is already in the catalog.

## Where it is specified

- **Names of endpoints and tables:** `Hosting.Given_an_exactly_once_endpoint_declaration`, and
  `ProductionSchemaCreation.Given_two_exactly_once_endpoints_whose_names_are_at_the_28_character_cap`.
- **Two endpoints in one domain database,** and the rules of the catalog:
  `SharedDomainDatabases.Given_two_exactly_once_endpoints_joined_to_one_domain_database`.
- **The process lock:** `Discovery.Given_two_hosts_each_starting_an_endpoint_with_the_same_name_and_id` specifies that a
  second process is rejected. `InternalSpecifications.Given_a_domain_database_storing_a_crashed_process_catalog_entry`
  specifies the start after a crash.
- **Handover between processes:** the namespace `ProcessHandover` in Compze.Tessaging.IntegrationSpecifications.
- **Creating the tables:** the namespace `ProductionSchemaCreation` in Compze.Tessaging.IntegrationSpecifications.
