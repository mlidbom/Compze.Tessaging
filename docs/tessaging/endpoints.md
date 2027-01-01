# Endpoints

An *endpoint* lets parts of a system that don't share a container send tessages to each other. It has its own container, with
the [LocalTessagingEngine](in-one-process.md) and the handlers that its declaration registers. It also has an identity, and
a transport server through which other endpoints reach it.

One process can host one or several endpoints. Endpoints in the same process communicate through their transport, exactly
as endpoints in different processes do. So you can move an endpoint to another process without changing how it communicates.

## Two kinds of endpoint

| | Best-effort endpoint | Exactly-once endpoint |
|---|---|---|
| Base class of the declaration | `BestEffortEndpointDeclaration<TIdentity>` | `ExactlyOnceEndpointDeclaration<TIdentity>` |
| Requires a database | No. | Yes: it joins a domain database. |
| Tevents it publishes | Local ones (`ITevent`) and best-effort ones (`IRemotableTevent`). | Every kind, including exactly-once ones (`IExactlyOnceTevent`). |
| Tevents it receives | Best-effort ones. | Best-effort ones and exactly-once ones. |
| TessageBus tommands it sends and handles | None. | Exactly-once tommands. |
| Where it stores what it knows about other endpoints | In memory, until its process ends. | In its database, across restarts. |

Both kinds serve tueries and typermedia tommands. An exactly-once endpoint has an *outbox*, which stores tessages until they
are delivered, and an *inbox*, which stores received tessages until they are handled. Both are in its domain database, and
make exactly-once delivery possible. A best-effort endpoint rejects the publishing of an exactly-once tevent: Compze never
silently weakens a guarantee.

## Declaring an endpoint

Declare an endpoint as a class. The two endpoints in this example send each other these tessages:

[!code-csharp[](endpoints.cs#tessages)]

The Accounts endpoint registers accounts, and records that their welcome emails were sent:

[!code-csharp[](endpoints.cs#accounts_endpoint)]

The WelcomeEmails endpoint sends a welcome email for each registered account, and then notifies the Accounts endpoint:

[!code-csharp[](endpoints.cs#welcome_emails_endpoint)]

### Identity

A declaration is usually also its own identity: it implements `IEndpointIdentity`, with a static `Name` and `Id`. The `Name`
is for humans. The `Id`, an `EndpointId`, identifies the endpoint across processes and restarts. So it is a fixed `Guid`,
which you generate once and never change. Code refers to another endpoint through its identity type, such as
`AccountsEndpoint.Id`, so the compiler checks the reference.

If several processes must refer to an endpoint that only one of them declares, make the identity a type of its own, in a
[tapi](~/docs/concepts.md#tapi) that they share. See [Processes on one machine](on-one-machine.md).

The name of an exactly-once endpoint is the prefix of its tables in the domain database. It must therefore be a letter
followed by letters, digits and underscores, with at most 28 characters.

### What a declaration overrides

A declaration overrides only what its endpoint uses. Each kind of handler has its own override. The override gets a
registrar that accepts only that kind, so you can't register a handler of the wrong kind:

| Override | Registers | Endpoint |
|---|---|---|
| `RegisterExactlyOnceTommandHandlers` | handlers of exactly-once tommands | exactly-once |
| `RegisterDeferredTommandHandlers` | handlers of exactly-once tommands that never run in the sender's unit of work: see [Delivery guarantees](delivery-guarantees.md) | exactly-once |
| `RegisterNonTransactionalAtLeastOnceTommandHandlers` | [nontransactional tommand handlers](nontransactional-tommand-handlers.md) | exactly-once |
| `RegisterExactlyOnceTeventHandlers` | handlers of exactly-once tevents | exactly-once |
| `RegisterBestEffortTeventHandlers` | handlers of all other tevents | both |
| `ObserveTevents`, `ObserveAdministrationTevents` | [observers](observing-tevents.md), and observers of [administration tevents](administration.md#observing-failures-administration-tevents) | both |
| `RegisterTueryHandlers`, `RegisterTypermediaTommandHandlers`, `RegisterNonTransactionalTypermediaTommandHandlers` | [Typermedia](~/docs/typermedia/declaring-an-api.md)'s handlers | both |
| `RegisterComponents` | the endpoint's other components, and the type mappings that it requires | both |
| `RequiredPeers`, `UnqueuedPeers`, `HandlerAvailabilityTimeout` | the endpoints for which it holds tevents until it discovers them, those for which it queues no best-effort tevents while they are disconnected, and how long a send waits for a handler: see [Delivery guarantees](delivery-guarantees.md) and [Readiness and waiting sends](readiness-and-waiting-sends.md) | both |
| `Declare` | everything else, such as a tevent store, on the endpoint's builder | both |

The builder that `Declare` gets is also an `ILocalTessagingEngineBuilder`. So one method can declare an application's handlers
both for an endpoint and for a container without endpoints. See
[Tessaging in one process](in-one-process.md#composing-the-engine).

A best-effort endpoint's declaration has no overrides for exactly-once handlers, because the endpoint has no database. If you
register a subscription in the wrong override, building the endpoint throws an exception that names the correct one. Be careful
with a subscription to a base type, such as `IRemotableTevent`, in a best-effort endpoint: it can match exactly-once tevents,
which the endpoint [rejects](delivery-guarantees.md#receivers).

### What handlers depend on

A handler gets its dependencies as parameters after its tessage. A handler that runs in a unit of work can also have the
unit of work as a parameter, of the type `IUnitOfWorkResolver`.

**Building the endpoint fails if the container can't supply what a handler or an observer needs.** Such a handler would fail
every time it runs. The error names each such handler, and the dependency path to what is missing.

- **Only what handlers need is checked.** A registered component that no handler depends on can have missing dependencies.
- **What a handler resolves itself isn't checked.** `unitOfWork.Resolve<T>()` fails when the handler runs. Prefer
  parameters.
- **What is resolved on first use isn't checked either:** what a component gets through an `IServiceResolver<T>`, and the
  members of an `IComponentSet<T>`.
- **A test can turn the check off,** when it builds a large endpoint to test a part of it. Call
  `AllowHandlersWithMissingDependencies()`, from Compze.Tessaging.Hosting.Testing.

> [!NOTE]
> The effects of an exactly-once handler within its transaction happen exactly once. An effect outside the transaction, such
> as the email above, happens again if the handler fails after it and is retried.

## Type identities

A tessage that is sent between endpoints contains the identity of its type. That identity must stay the same when you rename
or move the type. So every type that is sent is mapped to a `Guid`, its [type id](~/docs/type-ids.md), in a class that its
assembly declares:

[!code-csharp[](type-mappings.cs#type_mapper)]

Map the tommands that you send, the tevent interfaces that you subscribe to, and the tevent classes that you publish.

In `RegisterComponents`, each endpoint declares which assemblies' mappings it requires, with
`RequireMappedTypesFromAssemblyContaining<T>()`. It needs the mappings of these types:

- **The types that it sends, handles and subscribes to.** Building an endpoint that handles or subscribes to an unmapped type
  throws an exception that names the type.
- **Every type in the type closure of each tevent that it publishes.** The type closure is all types in the tevent's type
  hierarchy, including the type arguments of its interfaces. Another endpoint can subscribe through any of them. Publishing
  a tevent whose type closure contains an unmapped type throws an exception that names the type and its assembly.

An endpoint doesn't need mappings for other types that its peers handle or subscribe to, because none of them can match what
it sends or publishes.

A tevent type can't be published to other endpoints if one of its interfaces has a contravariant (`in`) type parameter. A
subscription could then use any derived type, in any assembly, as the type argument.

### Evolving a tapi

Upgrade the endpoint that serves a [tapi](~/docs/concepts.md#tapi), and publishes its tevents, first. The new version can add
types and supertypes. It can also add members to a typermedia result or to an existing tevent. Older clients and subscribers
read the members that they know and ignore the others, also in nested values. For example, an older WelcomeEmails endpoint
can still handle the registration tevent when Accounts adds a display name to it. Don't remove or rename a member that older
readers use, because this can break them.

An endpoint rejects a tommand or tuery with an unknown member, because ignoring an option could change what the caller
requested. The caller of a typermedia tessage gets a `TessageNotExecutedException` that identifies the member. For a durable
tommand, the receiver records a handling failure in its inbox.

The inbox of an exactly-once subscriber stores the body of a tevent as it arrived. The object that the handler gets doesn't
contain the ignored data, unless its type declares a `[JsonExtensionData]` member. When a publisher reads its own tevents
from the tevent store, an unknown member is still an error, as it is for snapshots and documents.

> [!WARNING]
> Before you publish a new tevent **type**, upgrade the endpoints that subscribe to it through a supertype. An endpoint that
> receives a tevent of a type that it doesn't map stops, and `IEndpoint.Stopped` faults with the reason. An exactly-once
> tevent stays in its publisher's outbox until the endpoint runs a version that has the type.

## The environment

A declaration doesn't say where its endpoint runs: which transport it uses, how it discovers other endpoints, and, for an
exactly-once endpoint, which domain database it joins. An `IEndpointEnvironment` declares this once, for all endpoints of a
deployment:

[!code-csharp[](endpoints.cs#environment)]

> [!NOTE]
> In an ASP.NET Core project, whose implicit usings include `Microsoft.AspNetCore.Builder`, the name `EndpointBuilder` is
> ambiguous. `using EndpointBuilder = Compze.Tessaging.Endpoints.EndpointBuilder;` resolves it.

Production and tests can host the same declaration, in different environments.

The domain database belongs to the domain, not to an endpoint. It contains the domain's own data, and any number of
exactly-once endpoints can join it, each with its own tables. So an endpoint's handlers can change the domain's data and
record their tessages in one transaction.

The environment above declares the PostgreSQL database `Accounts`, with a connection string that the application reads at
startup. If the application registers its `IConfiguration` in the container, `PgSqlDomainDatabase("Accounts")` reads the
connection string from `ConnectionStrings:Accounts` instead. `PgSqlTessagingSqlLayer()` adds the endpoint's tables to the
database. Compze.Tessaging.MicrosoftSql and .MySql have corresponding methods for SQL Server and MySQL.

## Hosting

An `EndpointHost` builds each registered declaration in its environment, with a new container builder from the factory that
you pass. It starts all its endpoints together, and disposes them together:

[!code-csharp[](endpoints.cs#hosting)]

The handler of the sent `RegisterAccountTommand` is in the sending endpoint, so it runs immediately, within the sender's unit
of work. It publishes an `AccountRegistered`, which is delivered to the WelcomeEmails endpoint, which sends a
`RecordWelcomeEmailSentTommand` back. [Delivery guarantees](delivery-guarantees.md) explains why the first tommand isn't sent
through the transport and the other tessages are.

Application code outside handlers accesses an endpoint's components through its `ServiceLocator`, as the example does.

If one of a host's endpoints stops on a failure, the host stops its other endpoints too. `IEndpointHost.Stopped` then faults
with the failure.

You don't need a host: `Build(containerBuilder, environment)` on the declaration builds an endpoint that you start and stop
yourself.

## The lifecycle

### Starting

An endpoint starts in three phases: it *listens* on a new address, *announces* the address, and starts *sending*. So an
announced address is always listening. When `StartAsync` completes, the endpoint has started, but it may not have discovered
the other endpoints yet. To wait for them, await its [readiness](readiness-and-waiting-sends.md).

- **Not inside a transaction.** Starting an endpoint or a host inside a transaction throws an `InvalidOperationException`
  before anything has started, because a rollback couldn't undo the start. You can then start it outside the transaction.
- **Cancelling a start.** If you cancel the token passed to `StartAsync` before the start completes, the endpoint retracts
  its address and stops, as when you cancel the token of `StopAsync`. The start then throws an `OperationCanceledException`.
  An exactly-once endpoint holds its [process lock](#one-process-at-a-time) until you dispose it, as after any stop. If you
  cancel the start of a host, all its endpoints stop, including those that had already started.
- **A start that fails.** If a start fails after it has claimed the endpoint, it stops the endpoint, and then throws the
  failure. If one of a host's endpoints fails to start, the host's `StartAsync` stops those that did start. It then throws an
  `AggregateException` with the failures to start, followed by any failures to stop. So a host's start either starts all its
  endpoints, or leaves none running.
- **Stopping an endpoint that is starting.** If you stop or dispose an endpoint before its start has completed, or if
  [another process requests it](#handing-over-to-a-new-process), its `StartAsync` throws without waiting for the stop. So the
  endpoint may still be stopping. To know when it has stopped, await its `Stopped` task.

### Stopping

Disposing an endpoint stops it first. You can also call `IEndpoint.StopAsync`. A stopped endpoint can't be started again.

During a stop, the endpoint accepts no new work from other endpoints, retracts its address, and finishes the work that it has
accepted. Its inbox handlers and observers can still call the endpoint itself while they finish. The stop has a grace period
of 30 seconds in total. After that, the stop is *forced*: the cancellation tokens of running calls and inbox handling
attempts are cancelled. Cancelling the token passed to `StopAsync` forces the stop immediately, and so does a fatal failure
of the endpoint.

An exactly-once endpoint handles the tessages in its inbox before it stops, except the following ones. It handles these when it
is started again:

- a tessage that is waiting to be retried, and the tessages ordered after it
- the tessages of an [offline ordering partition](offline-ordering-partitions.md)
- the tommands of [nontransactional handlers](nontransactional-tommand-handlers.md), whose running handling attempts are
  cancelled as soon as any stop begins, which doesn't count as a failed attempt

The time limits of a stop use the endpoint's clock, the `TimeProvider` that is registered in its container. A test that
registers a `FakeTimeProvider` ends them by advancing it.

- **A normal stop loses no calls.** The endpoint executes the calls from other endpoints and clients that had arrived when its
  stop began, and waits until each caller has received its responses. Only when it stops for a successor does it cancel slow
  tueries, as described below. Every later call waits for the endpoint's next process. See
  [Calls during a restart](readiness-and-waiting-sends.md#calls-during-a-restart). If a caller's process hangs, the stop can take
  up to five seconds longer, within the 30 seconds. The endpoint then closes the connection, and logs a warning.
- **A forced stop can leave calls without a response.** It closes every connection immediately. The caller of a tommand that
  was being executed gets a `TessageOutcomeUnknownException`.
- **Not in a unit of work that has published or sent through the endpoint.** `StopAsync` and disposal then throw immediately,
  because they would wait for the unit of work, and it for them. The endpoint continues to run.
- **Stop the application's own work first.** The stop waits for the units of work that the application itself runs, such as
  through `IIndependentLocalTypermediaNavigator` or `IIndependentTommandSender`, if they have already published or sent
  through the endpoint. Otherwise, one could commit after the endpoint's next process has taken over its inbox. A stop never
  cancels them, not even when it is forced. It rejects any other unit of work that publishes or sends. So stop such work, or
  wait for it to end, before you stop the endpoint. If the endpoint
  [hands over to a new process](#handing-over-to-a-new-process), do this in `OnHandoverRequested`.
- **Observers that publish.** When the inbox handlers have finished, the endpoint rejects all publishes, including those of
  observers. If a dynamic observer's publishes must complete, end the observer with `EndAsync` before the stop. See
  [dynamic observers](observing-tevents.md#dynamic-observers).
- **Stopping for a successor.** Use `IEndpoint.HandOverToSuccessorAsync(successorAnnouncementTimeout)` instead of `StopAsync`
  when a new instance of the endpoint will announce itself within that time, such as when an application restarts to update
  itself. This has two effects:
  - A program that looks up the endpoint in the interprocess registry meanwhile waits for the successor. See
    [Processes on one machine](on-one-machine.md#handing-an-endpoint-over-to-its-successor).
  - A slow tuery doesn't delay the stop. The endpoint cancels the tueries from other endpoints and clients that are still
    running after one second, and their callers send them to the successor. This works only if the handler of a slow tuery
    observes its cancellation token. See [Slow tueries in a handover](readiness-and-waiting-sends.md#slow-tueries-in-a-handover),
    which also says when such a tuery can fail.

### When a stop times out or fails

- **`StopAsync` can time out.** If work still uses the endpoint's resources five seconds after the stop was forced,
  `StopAsync` throws a `TimeoutException`. It names the current phase of the stop, and when each phase began. It lists the
  tueries, tommands and other tessages that the endpoint is still executing for other endpoints, clients and itself, each with
  its type and for how long it has been executed. If the stop is waiting for units of work that the application itself runs, the
  exception also identifies each one, by the first tessage that it published or sent.
- **The stop then continues in the background,** and `IEndpoint.Stopped` stays pending until it has finished. Work that is still
  running retains its scopes. An exactly-once endpoint holds its process lock until all work that writes to its database has
  finished. If waiting for that work fails, the endpoint holds the lock until its process exits.
- **A fatal failure is reported even if work is still running.** `IEndpoint.Stopped` and `IEndpointHost.Stopped` then fault
  when those five seconds have passed, or immediately if the failure occurs later. The exception contains the failure, the
  phase that is still running, and whether the endpoint still holds its process lock.
- **Disposal after a timeout.** If work is still running when you dispose the endpoint or its host, the disposal throws the
  `TimeoutException`. When the work has ended, the endpoint disposes its container on the thread pool, and then releases its
  process lock. A host releases its own resources when all its endpoints have been disposed. You don't need to retry, but a
  second call to `IAsyncDisposable.DisposeAsync` waits for this release and throws any failure, which is also logged.
- **Components that must be disposed on a specific thread.** Wait until `IEndpoint.StopAsync` has finished, and then dispose
  the endpoint on that thread. A stop alone never disposes the container, not even if it times out.
- **A failed stop.** `IEndpoint.Stopped` faults with the failure, and `IEndpoint.StopAsync` throws it. Disposal throws it only
  if the disposal itself started the stop. The same applies to a host's disposal, for each of its endpoints.
- **Disposal also throws failures from while the endpoint ran.** An exception from a tevent observer, or from the handler of a
  best-effort tevent from another endpoint, is logged when it occurs. When the endpoint is disposed, the disposal throws an
  `AggregateException` that contains all of them.

### One process at a time

An exactly-once endpoint runs in one process at a time. When it starts, it *claims* the endpoint by taking a process lock. If
another process holds the lock, the start throws an `EndpointAlreadyRunningInAnotherProcessException`.

- **After a crash,** the lock is released, and the endpoint can start again immediately.
- **Otherwise, the endpoint holds the lock until it is disposed.** Disposal first disposes the container, and then releases the
  lock. So when another instance can claim the endpoint, everything that the container held, such as a memory image state
  store, is free.
- **To start the endpoint again in the same process,** dispose the old instance first. A stopped endpoint still holds the lock.

Use `OnClaimed(work)` for work that must run before any handler, while no other process runs the endpoint. An example is the
first load of a memory image state store. The work runs when the endpoint has been claimed and its storage is ready, before
the endpoint handles tessages or listens.

- **The work can publish and send.** What it publishes or sends in a unit of work is delivered as usual. Tommands that the
  endpoint sends to itself are handled after those that its previous process left unhandled.
- **It reaches only the endpoints that this endpoint has discovered in an earlier run.** The endpoint discovers others only
  after it has started.
- **If the work throws,** the start fails, and the endpoint stops.

### Handing over to a new process

Declare `EnableProcessHandover(timeout)` on an exactly-once endpoint to let a new process take the endpoint over from the
process that runs it, such as when a new version of an application replaces the running one:

1. The new process starts the endpoint. It requests the endpoint from the running process, and waits for at most `timeout`.
2. The running endpoint runs its `OnHandoverRequested` work, described below. It stops as with `HandOverToSuccessorAsync`, which
   [cancels slow tueries](readiness-and-waiting-sends.md#slow-tueries-in-a-handover), disposes its container, and releases its
   process lock. Its `Stopped` task then completes, and the application can end the process.
3. The new process claims the endpoint. Everything that the old container held, such as a
   [memory image state store](~/Compze/Teventive/Taggregates/_docs/the-memory-image-state-store.md), is now free. The new
   process handles the tessages that the old one had not handled, in their order.

The processes communicate through the endpoint's database, so they can run on different machines. The stopping endpoint also
marks the handover in the interprocess registry. A process that looks up the endpoint there meanwhile waits for the new
process, for at most `timeout`.

- **Every process that takes over the endpoint, or gives it up, must declare it.** Without it, a start is rejected immediately
  while another process runs the endpoint, and a running process receives no requests.
- **`timeout` must be finite, and must cover the whole handover:** the `OnHandoverRequested` work, the 30 seconds of the stop,
  and the disposal of the container, which has up to two more minutes.
- **If the timeout expires,** the start throws an exception. It says that the running process didn't hand over the endpoint in time
  or, if another process's request was in progress the whole time, that the new process couldn't request the endpoint.
- **A request can arrive while the endpoint is still starting,** such as during its `OnClaimed` work. The endpoint then hands
  over immediately, without its `OnHandoverRequested` work, and its start throws an exception that says so.
- **Test clocks.** The running endpoint checks for a request every half second, on its registered `TimeProvider`. A test that
  freezes this clock must advance it before the endpoint sees a request. The new process measures `timeout` on its own
  registered `TimeProvider`, but tries to take the lock in real time. If its clock is frozen, its start never times out, and
  still claims the endpoint when the running process releases it.

In a handover, the endpoint stops itself, so the application can't stop its own work first. Use `OnHandoverRequested(work)` to
stop what the application runs through the endpoint outside its handlers, such as loops, timers or hosted services that
publish or send:

- **The work runs before the endpoint stops.** The endpoint still runs normally, so the work can publish and send.
- **The endpoint waits until the work ends,** however long it takes. This time counts against the new process's `timeout`.
- **Its cancellation token is cancelled** when no process requests the endpoint any more, such as when the new process has
  timed out, and when a stop of the endpoint that began meanwhile is forced.
- **The handover always continues** when the work has ended, even if it was cancelled or threw. `Stopped` reports what it
  threw.
- **You can declare several,** which run in the order they were declared. They require `EnableProcessHandover` on the
  same endpoint.

### Two instances of a best-effort endpoint

A best-effort endpoint has no process lock. So a new instance can start while an old one is still running, as in a handover to
a new process. When the two discover each other through the registry that they share, the instance that started last continues
to run, and the registry lists only that one. The other instance stops: its `Stopped` task faults, or its start fails if it
is still starting. The exception names the newer instance and its address.

The clocks of the machines determine which instance started last. If they differ by more than the time between the two starts,
the instance that actually started last can be the one that stops.
