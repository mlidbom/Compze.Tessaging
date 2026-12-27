# Tessaging's administration bus: what is left to build

The **administration bus** is a planned bus for administering Tessaging's endpoints in production. It is separate from **the
application's bus**, which carries the tessages of the application's domains.

## Status

- **Increments 1 and 2 are built.** An endpoint's own process can list and retry the endpoint's failed tessages, and observe its
  administration tevents. The published page [Administering endpoints](https://compze.net/docs/tessaging/administration.html)
  describes this. A typermedia tessage can be [addressed to one
  endpoint](https://compze.net/docs/typermedia/endpoint-addressed-tessages.html). How a retry preserves exactly-once handling is
  in [the tevent delivery model](../tevent-delivery-model.md).
- **[Increments 3 to 8](#increments) are designed.** Build each one when a consumer needs it.

## Decided by Magnus

On 2026-11-28:

- **Every endpoint serves its own administration, on an administration bus** that shares no resources, transports or ports with
  the application's bus. It is not an endpoint of its own.
- **The administration API is a typermedia API on the administration bus.** The types that a consumer holds are public, and the
  great majority are internal.
- **Administration tevents are observed through an API of their own,** not through `ObserveTevents`, whose guarantees they don't
  have. They can come from a unit of work that rolled back, or while one runs. Publishing one never blocks or noticeably slows the
  handling that causes it.
- **Delivery is never guaranteed.** Guaranteed delivery would cost too much, and a failing handler of an administration tessage
  would itself need administration.
- **The administration transport starts as named pipes,** since no bus has security yet. It must work across the network in real
  applications.
- **It starts first and stops last.**

On 2026-12-21:

- **Each tuery and tommand contains the endpoint that it goes to** (`IEndpointAddressedTypermediaTessage`). No caller names an
  endpoint, and no navigator belongs to one.

## The design in short

1. **Every endpoint joins the administration bus through an administration transport:** a transport server on its own port or
   pipe, with its own connections, limits and registry. It is still the same endpoint, with the same `EndpointId`.
2. **Every endpoint serves an administration API about itself there:** tueries to read, and tommands to act. They are executed at
   most once, outside the inbox.
3. **An administration tevent reports something about the endpoint that publishes it.** It is routed by type, like any tevent. It
   reaches only the observers that are connected at that moment, and is otherwise dropped. A drop is reported, so that an observer
   knows that it must read the endpoint's state again.
4. **The endpoint's own tables are the durable record.** An administration tevent says only when to read them again. The
   administering side reads them through the endpoint, never directly, because the endpoint owns its inbox, its handling claim and
   its handlers.
5. **Only the endpoint that owns state changes it.** A running endpoint does so through its administration API. The state of a
   stopped or retired endpoint is changed by a process that holds the endpoint's process lock meanwhile.
6. **Administration works while the application's handling is blocked.** The administration transport serves it, not the inbox. So
   neither a tessage that blocks the ordered queue nor the inbox's limit of 20 concurrent handling attempts can block it.
7. **Authorization is above the transport,** so that it applies to every transport.

## What it is needed for

| Need | Increment |
|---|---|
| List the failed tessages of other endpoints, and retry them | 3 |
| Be notified when a handling attempt fails, or a tessage is marked failed, in another endpoint | 4 |
| Know when the whole application can be stopped: [quiescence](#quiescence) | 5 |
| Resolve tessages that will never be delivered, separately for tevents and tommands. Archive them. Reject the removal of a peer while any undelivered or stranded tessage is bound to it. See [Peers](../peers.md), "Removing known peers" | 6 |
| Drop the storage of a retired endpoint. See `ITessagingSqlLayer.IEndpointCatalogSqlLayer` and [storage](../storage.md) | 7 |
| Authorize callers by type of tessage, above the transport | 3, 8 |

In general, running Tessaging in production requires the following, securely, and across processes and machines:

- **To see** which endpoints exist, which of them run, and where; which peers each one knows; what each one contains: failed
  tessages, undelivered tessages for a peer that is down, stranded tessages, and best-effort queues; and which process holds a
  process lock.
- **To act:** retry a failed tessage, archive what will never be delivered with the decision recorded, remove a peer that is gone
  for good, and drop the storage of a retired endpoint.
- **To be notified** that a handling attempt failed, a tessage was marked failed, tessages were stranded, or an endpoint lost the
  session of its process lock. For alerts, a console, an application's log, or an operation of the application that waits for a step. Only the first
  two have an administration tevent today.
- **To stop and start safely:** readiness and quiescence.

## Principles for the bus

- **It shares only the endpoint's identity, process and database with the application's bus.** So a burst of administration
  tevents can't fill the application's best-effort queues or make a publish fail with a `BestEffortTeventQueueOverflowException`,
  and nothing that the application does can starve administration.
- **It uses Tessaging's own machinery:** routing by type, advertisements, discovery through a registry, and routers with
  connections by `EndpointId`. It adds only a delivery rule.
- **Every administrative operation can be repeated safely.** It takes effect only if its precondition holds. For example, a retry does so only for a
  tessage that is marked failed.
- **Nothing is queued for an administering endpoint that isn't connected.** So an administration UI that is connected only
  sometimes never causes the other endpoints to store anything, and costs them nothing while it is disconnected.
- **No administrative operation is an exactly-once tommand.** Besides Magnus's reasons, an ordered tommand would have to wait in
  the inbox behind the very tessage that blocks the queue.

## 1. Every endpoint on the administration bus

- **The administration transport responds for the endpoint's `EndpointId` and name.** Nothing is declared twice. The
  administration side has no identity, container or lifecycle of its own.
- **Its registry is derived from the application's registry.** Endpoints that discover each other through a registry also discover
  each other's administration transports, without configuration. No application router ever sees an administration address.
- **It has its own advertisement,** in the existing format. It lists the administration tevents that the endpoint's observers
  subscribe to, and the administration API that the endpoint serves.
- **It has its own known peers, only for the lifetime of the process.** Nothing about them is stored in the endpoint's database,
  so an administration UI leaves no known peer behind.
- **It connects only where a connection is used:** to the endpoints that subscribe to administration tevents that this endpoint
  publishes, and to the endpoints that it is administering.
- **It starts first and stops last.** `StartAsync` starts the administration transport before the application's bus, and
  `StopAsync` stops it after. So you can see an endpoint whose start hangs, such as in its recovery scan or while it waits for its
  database. An operation on the inbox is rejected before the recovery scan and after the stop.

## 2. The administration API

`IAdministrationNavigator`, `EndpointAdministration` and the resources are built. Increment 3 adds the other endpoints:

```csharp
public interface ITessagingAdministration
{
   ///The endpoints that this endpoint has discovered on the administration bus, besides itself.
   IReadOnlyCollection<IAdministeredEndpoint> DiscoveredEndpoints { get; }
}

///An endpoint on the administration bus.
public interface IAdministeredEndpoint
{
   EndpointId Id { get; }
   string Name { get; }

   //todo: This sketch is from before the decision of 2026-12-21 that no navigator belongs to one endpoint. Instead of a navigator,
   //   give this the start of the endpoint's administration API, with tueries that are addressed to this endpoint.
   IAdministrationNavigator Navigator { get; }
}
```

- **The entry tueries of `EndpointAdministration` must be addressed too.** `RetryFailedTessageTommand` already is. The entry
  tueries aren't, since increment 1 reaches only the endpoint itself.
- **The bus uses its own wire format,** the one that discovery uses (`EndpointInformationQuerySerializer`), which then gets a more
  general sname. So an administration UI can administer endpoints regardless of the serializer that each declares.
- **A tessage goes to the address that the router has for the endpoint at that time.** So a link or a form taken from a resource
  still works after the endpoint has restarted at a new address.
- **If the endpoint can't be reached, the call fails immediately,** without waiting for the handler-availability timeout. An
  administrator wants to see that it is down.
- **A handler runs once.** The administration bus has its own executor, without the retries of `TypermediaHandlerExecutor`, which
  runs a tommand's handler up to five times if its transaction is a deadlock victim.
- **A page that only structures the API creates its own result** in the caller's process, without a call (Magnus, 2026-11-28).
  Only a page that shows the endpoint's state is executed by the endpoint.
- **Each kind of endpoint serves what it has.** A best-effort endpoint serves its identity, its known peers and its best-effort
  queues. An exactly-once endpoint also serves its inbox, its outbox and its stored known peers. A part that an endpoint doesn't
  have returns an empty result.

## 3. Administration tevents across the bus

- **A tevent goes to each subscriber that is connected when it is published,** through a small send buffer for each connection. If
  the buffer is full or the send fails, the tevent is dropped for that subscriber. Nothing is queued for a subscriber that is
  down, or held for one that hasn't been discovered. The publisher never fails. A slow subscriber loses only its own tevents.
- **A drop is detected by a sequence number.** Each tevent contains its number in the publisher's stream to that subscriber, and
  the publisher's process instance. If the observing endpoint sees a gap, or a new process instance of an endpoint that it knew,
  it notifies its observers with an `IAdministrationTeventsDropped` for that endpoint. They then read the state again. A UI also
  reads it when it first discovers an endpoint.
- **The failed tessage is sent as text, with the name of its type.** The observing side always gives its observers the untyped
  tevent, and also the typed one, `ITessageMarkedFailed<TTessage>`, if it maps the type.
- **An observer must be able to get the same mark more than once.** The endpoint publishes `ITessageMarkedFailed` again at each
  start, for every tessage that is still marked failed. An observer identifies it by its `TessageId`.
- **The tevents never enter an inbox or outbox,** and use the administration transport. So they can't affect the delivery order
  between two endpoints.
- **A retry can race an observer.** For example, an operation of the application that is notified that its step failed can end, while an
  administrator retries the step. The operation must decide what it means if the step then succeeds.

## 4. Administering several endpoints

- **Any endpoint can administer the endpoints that it discovers on the administration bus.** `DiscoveredEndpoints` returns those
  that its administration registry currently lists. This costs nothing until it is called.
- **An administration UI is an endpoint like any other,** a best-effort one, which may have nothing to do with the application's
  bus. Magnus expects a Blazor app that runs in an endpoint, or an Avalonia app. Both can use these interfaces.
- **Its `EndpointId` must be stable,** because other endpoints store it as a known peer if it also uses the application's bus.

### Quiescence

An application is **quiescent** when no work is in flight that a stop would lose. It can then be stopped or updated safely. The
idea is Magnus's. This is only a sketch, and increment 5 must design it in detail. Quiescence is the counterpart of
[readiness](https://compze.net/docs/tessaging/readiness-and-waiting-sends.html#readiness), which indicates that an endpoint can
begin to accept traffic.

- **Each endpoint reports its counts of unfinished work,** each marked as *durable* or *volatile*:
  - **Durable** work survives a stop, such as the undelivered rows in the outbox for a peer that is down.
  - **Volatile** work is lost by a stop, such as the tevents in the best-effort queues, with the places that open transactions
    have reserved there, and the calls and handling attempts that are running.
- **The endpoints already have the data:** the outbox's undelivered rows for each receiver, the length of each best-effort queue,
  the inbox's unhandled tessages, and the exchanges in flight on each connection.
- **The administering endpoint adds them up,** for every endpoint in the registry and every known peer. The application is
  quiescent when every volatile count is zero in two consecutive rounds. One round isn't enough, because a tessage can move from
  one endpoint to another while they are read.
- **All kinds of tessages count.** A tuery in flight prevents quiescence, as a queued tevent does.
- **An application first stops producing new work, then waits for quiescence, and then stops.** A later administrative operation to
  pause sending could help with the first step.

## 5. Authorization

- **Today, no transport authenticates its callers.** A named pipe accepts only the current user (`PipeOptions.CurrentUserOnly`).
- **The administration bus adds a risk:** it gives access to the bodies of failed tessages, which can contain personal data, and to
  administrative operations.
- **In increment 3, the default administration transport is named pipes,** whatever transport the application's bus uses, because
  they accept only the current user. They are part of Compze.Tessaging, so the default needs no other package. An endpoint can
  declare another transport, such as in a lab on an isolated network:

  ```csharp
  public EndpointBuilder AdministrationTransportProtocol(Action<IComponentRegistrar> registerProtocol);
  ```

- **The check is made when the administration transport handles a request, before it is dispatched,** so that it applies to every
  transport. The transport passes what it knows about the caller, which today is "this machine's user" or nothing.
- **Real applications need administration across the network.** This waits for a transport that authenticates its callers, as the
  application's bus does. See [TCP across machines](tcp-transport-and-discovery-across-machines.md#security). The administration
  bus has its own addresses, so it can then listen on another network interface than the application's bus, as Akka Management
  usually does.
- **Increment 8 adds authorization for each operation,** once a transport authenticates its callers. For example, reading the bodies can
  need another permission than retrying.

## 6. Administration of stopped endpoints

A stopped or retired endpoint serves nothing, but its storage is still in its domain database: failed tessages, and undelivered
tessages for its peers.

- **A process whose endpoint joins the same domain database can act on the storage of another endpoint,** through the SQL layers
  for that endpoint's tables, while it holds that endpoint's process lock.
- **The lock ensures that the operation and the endpoint never run at the same time.** During the operation, a start of the
  endpoint is rejected with an `EndpointAlreadyRunningInAnotherProcessException` that names the administering process. While the
  endpoint runs, the operation is rejected. So the operation sees the tables as the endpoint's last process left them, and the
  next process sees them as the operation left them.
- **Possible operations:** retry a failed tessage by marking it unhandled, so that the recovery scan of the next start enqueues it.
  Archive a failed tessage. Drop the storage, which is rejected while the tables contain anything unfinished.

## The operations that are left to build

| Operation | Endpoint | Who performs it | Increment |
|---|---|---|---|
| Read and retry failed tessages from another endpoint | Exactly-once | The running endpoint | 3 |
| Observe failed handling attempts and marks in another endpoint | Exactly-once | Observers on the bus | 4 |
| Read the counts of unfinished work, and wait for quiescence | Both | Each running endpoint. The administering endpoint adds them up | 5 |
| Archive a failed tessage | Exactly-once | The running endpoint | 6 |
| Resolve a stranded or undelivered tessage: archive it, or send it again | Exactly-once | The sending endpoint | 6 |
| Remove a known peer. Rejected while any undelivered or stranded tessage is bound to it | Both | The endpoint that knows the peer | 6 |
| Retry or archive the failed tessages of a stopped endpoint | Exactly-once | A process that holds its process lock | 7 |
| Drop the storage of a retired endpoint | Exactly-once | A process that holds its process lock | 7 |

## What the later operations must ensure for exactly-once delivery in order

- **Archiving moves a row to the archive tables** in one transaction of the same database, with the decision and who made it. The
  tessage is never handled or delivered after that.
- **An archived outbox row must leave its delivery stream for good.** The calculation of the declared predecessor must exclude it,
  as it excludes a stranded row today. Otherwise the rows after it wait forever.
- **A stranded tessage that is sent again needs a new sequence number.** The receiver's high-water mark has passed the old one, so
  the receiver would take it for a duplicate. It goes to the end of the stream, out of order. If the receiver has never admitted
  it, it is then admitted once.
- **A known peer can't be removed while any row is bound to it,** undelivered or stranded. So rows for a removed peer can't exist.
  This makes the assertion about first contact in `Outbox.PeerLifecycleObserver` a true invariant. See [Peers](../peers.md).

## What belongs elsewhere

- **Metrics and traces** belong to .NET's `System.Diagnostics.Metrics` and `ActivitySource`, which every monitoring tool reads.
  Compze can't improve on them. They would be recorded above the transport, as separate work.
- **Readiness** stays `IEndpoint.AwaitReadinessAsync`, which the application itself awaits when it starts.
- **The testing host's tracker of tessages in flight** is still what tests use to wait until no tessages are in flight. It also
  tracks the tessages in transit between two endpoints in the same process, which the endpoints' counts can't include.
- **The application's discovery** stays on the application's transport.

## Increments

Each one builds without warnings, passes the full suite on SQL Server, PostgreSQL and MySQL, and can be released alone. It is
specified only through the public API.

1. **The endpoint's own failed tessages, in its own process.** Built.
2. **Tessages that are addressed to one endpoint.** Built for the application's bus, 2026-12-21.
3. **The administration bus:** its transport, registry and advertisement, the administration API on it, `DiscoveredEndpoints`, and
   the default authorization. For a UI or a tool.
   - **Required: a specification of the API's wire format** (Magnus, 2026-11-28: "Please ensure somehow that we do not forget
     this."). A tommand from one version of an endpoint, such as a resource's `Retry`, must be readable by the version that it is
     posted to, such as during a rolling restart. The classes behind `IAdministrationTuery` and `IAdministrationTommand` are
     internal, so no public type shows their format. The specification must serialize and deserialize each of them with the bus's
     serializer, and fail when the serialized form of one changes. A `todo:` in
     `Administration/_private/_AdministrationTessages..Interfaces.cs` says the same.
4. **Administration tevents across the bus,** to the observers that are connected, with `IAdministrationTeventsDropped`.
5. **Counts of unfinished work, and quiescence.**
6. **The archive tables, resolving tessages separately for tevents and tommands, and removing a known peer.**
7. **Administration of stopped endpoints,** and dropping their storage.
8. **Authorization for each operation,** once a transport authenticates its callers.

## Calls made on judgment, for Magnus to overrule

- **A drop is reported by sequence numbers,** which costs a counter for each subscriber.
- **The administration bus tracks its known peers only for the lifetime of the process,** and derives its registry from the
  application's.

## Not in this design

- **Moving a failed tessage of a retired endpoint to the inbox of its successor.** This is possible within one domain database,
  outside every delivery stream, if a consumer needs it.
- **Pausing sends before an update.** This is primarily the responsibility of the application.
- **Failover,** with two processes for one endpoint. [Tessaging](../tessaging.md) leaves it to separate work.
- **A UI.**
