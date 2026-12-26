# Compze hosting

This document explains hosting: what runs when a Compze application runs, how its parts work together, and how the same
code hosts production applications and tests. The website describes it for users, in
[Endpoints](https://compze.net/docs/tessaging/endpoints.html).

## Overview

### What a running Compze application is

A Compze application consists of one or more **endpoints**. An endpoint is the unit of isolation and deployment, similar
to a service. It has its own dependency injection container, its own tessage handlers, and its own transport server. An
exactly-once endpoint also has its own tables in a database. Endpoints don't call each other's code. They communicate by
sending tessages. Several endpoints can run in one process, or each in its own process, and this makes no difference to
how they communicate.

**Hosting** is everything between the handlers and the domain logic of an application, and a running system. It builds
the container of each endpoint, registers what is needed to deliver tessages, starts the transport in a safe order, lets
the endpoints discover each other, and stops everything cleanly. An endpoint controls its own lifecycle: you can build,
start and dispose it yourself. A **host** is optional. It controls the lifecycles of several endpoints in one process,
and does nothing that an endpoint can't do alone.

### Two communication styles

Compze has two communication styles. Both are built on Tessaging, in which endpoints communicate through *tessages*,
messages that are routed by their .NET type. The names of Compze's message types begin with a *t*: a *tevent* is an
event, a *tommand* a command, and a *tuery* a query.

- **TessageBus** is asynchronous messaging. Handlers publish tevents and send tommands. A subscriber receives every
  tevent whose type is compatible with its subscription. An inbox and an outbox provide transactional, exactly-once
  delivery. Use it to notify others of what has happened, without waiting for them.
- **Typermedia** is request and response. It applies the principle of hypermedia, to navigate an API by following links,
  to .NET types. A client executes tueries and tommands, and follows the typed results to the next step. Use it when the
  caller needs the result.

The type of a tessage determines everything about it: its kind, its delivery guarantee, whether it is handled in a
transaction, whether it can be sent to other endpoints, and whether the sender waits for it. The interfaces that the
type implements declare this, and they determine how the tessage is delivered.

### What an application can build

An application can build three things, all from Compze.Tessaging.
[Tessaging](../../Compze.Tessaging/dev_docs/tessaging.md) explains the kinds of tessages, the consistency model and the
engine.

1. **The LocalTessagingEngine,** for an application whose tessages never leave one container: see [the
   engine](#the-engine-tessaging-without-endpoints). It isn't an endpoint. It has no identity, no address and no
   transport.
2. **An endpoint.** This is an engine with an identity and a transport. There are two kinds, which differ in the
   guarantees of what they send to and receive from other endpoints:
   - `BestEffort.BestEffortEndpoint` has no database. It publishes and receives best-effort tevents, with a queue in
     memory for each peer.
   - `ExactlyOnce.ExactlyOnceEndpoint` can also publish and receive exactly-once tevents, and send and handle TessageBus
     tommands. For this, it has an inbox, an outbox, and a peer registry in its domain database, and provides the
     interfaces that send tommands.

   Both handle tueries and typermedia tommands.
3. **A client that isn't an endpoint,** `Client.TypermediaClient`. It has a navigator and a transport client, and no
   server. Use it in an application that only calls the typermedia of endpoints. It discovers them through a registry,
   as an endpoint does. If the addresses are known, `IEndpointRegistry.FromAddresses` creates such a registry.

What an endpoint consists of is declared with parameters: its transport, its domain database if it is exactly-once, its
registry, how it treats other endpoints, and its handlers. The handlers are registered in the same way for an endpoint
and for a container without endpoints. If the transport or the database is missing, building the endpoint throws an
exception that names it.

## The structure of the code

| Layer | Where it is | Does it depend on the communication styles? |
|---|---|---|
| **Contracts** | The namespace `Compze.Tessaging.Endpoints`: `Endpoints.IEndpointHost`, `Endpoints.IEndpoint`, `Endpoints.EndpointId` and `Endpoints.EndpointConfiguration`. Its child namespace `Discovery` contains `Discovery.EndpointAddress`, `Discovery.IEndpointRegistry` and `Discovery.IEndpointAddressAnnouncer`. | No. |
| **The host** | Compze.Hosting | No. `Compze.Hosting.EndpointHost` starts, stops and disposes endpoints, whatever they do. |
| **The engine, the endpoints and the client** | Compze.Tessaging: the namespaces `Compze.Tessaging.Endpoints`, `Compze.Tessaging.Engine` and `Compze.Tessaging.Typermedia` | Yes. Every endpoint contains both styles. |

The host doesn't know what an endpoint contains. For each declaration that is registered, it passes a new container
builder from its factory, and its environment, to the declaration's `Build` method, and gets the endpoint
(`EndpointHost.RegisterEndpoint`). Only the outermost layer, which is the application or the test, defines what each
endpoint is.

## Endpoints and hosts

An endpoint is declared as a class, and the same declaration can be built in every host. This is an example. [Endpoint
declarations](../../Compze.Tessaging/dev_docs/endpoint-declarations.md) explains identities, environments, the steps of
the build, and the reasons for this design.

```csharp
class AccountManagementEndpointDeclaration : ExactlyOnceEndpointDeclaration<AccountManagementEndpointDeclaration>, IEndpointIdentity
{
   public static string Name => "AccountManagement";
   public static EndpointId Id { get; } = new(Guid.Parse("..."));

   protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMyDomainTypeMappings();

   protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => handle
      .ForTevent(async (IAccountTevent tevent, IUnitOfWorkResolver unitOfWork) => ...);

   protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
      .ForTuery((GetAccountTuery tuery) => ...);
}

class ProductionEnvironment : IEndpointEnvironment
{
   public void Configure(EndpointBuilder endpointBuilder) => endpointBuilder
      .TcpEndpointTransport(listenAddress: IPAddress.Loopback)
      .ParticipateIn(registry);

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
      endpointBuilder.ConfigurePersistence(registrar => registrar.PgSqlDomainDatabase("AccountManagement")
                                                                 .PgSqlTessagingSqlLayer());
}

var host = EndpointHost.Production.Create(CreateContainerBuilder, new ProductionEnvironment());
var endpoint = host.RegisterEndpoint(new AccountManagementEndpointDeclaration());
await host.StartAsync();
```

- **The declaration defines what the endpoint is:** its identity, its handlers, and how it treats other endpoints. The
  compiler checks the identity: it consists of the static members of `Endpoints.IEndpointIdentity`, and usually the
  declaration implements this interface itself.
- **The environment contains everything that depends on the deployment:** the transport, discovery and, for an
  exactly-once endpoint, the domain database.
- **The order of the build:** first the environment, then the properties and the registration methods of the
  declaration, and last its general method `Declare`, which gets the whole builder. Stores are registered there, for
  example with the tevent store's `HandleTaggregate` or the document db's `HandleDocumentType`. After the build, the
  handler map can't change, and all methods of the builder throw exceptions.
- **Other packages provide the methods for the environment.** `NamedPipeEndpointTransport()` or
  `TcpEndpointTransport(listenAddress)` declares the transport. Within
  `ExactlyOnceEndpointBuilder.ConfigurePersistence`, `MsSqlDomainDatabase(...)`, `PgSqlDomainDatabase(...)` or
  `MySqlDomainDatabase(...)` registers the connection pool of the engine. Then each SQL layer that the endpoint uses is
  registered, such as `PgSqlTessagingSqlLayer()`.

## The lifecycle phases

Each endpoint controls its own lifecycle:

- **`IEndpoint.StartAsync` has three phases:** the endpoint listens, then announces its address, and then starts to
  send.
- **`IEndpoint.StopAsync` does the reverse:** the endpoint retracts its address, stops sending, and stops listening. It
  then finishes the work in its inbox.
- **Disposal** stops the endpoint if it hasn't stopped yet, disposes its container, and then releases its process lock.
  If components must be disposed on a specific thread, stop the endpoint first, and then dispose it on that thread.
- **A stopped endpoint can't be started again.**

Because of the order of the phases, an announced address is always one on which the endpoint listens, however the
endpoints are distributed among processes.

**There is no order between endpoints,** on purpose. A host starts all its endpoints in parallel. An order between them
could be ensured only within one process. Whether endpoints have discovered each other doesn't depend on whether they
are in the same process. Readiness, waiting sends, queues for disconnected peers, and `EndpointBuilder.RequirePeers`
handle this in all cases.

What an endpoint does in each phase:

1. **Listening.** An exactly-once endpoint first registers itself in the endpoint catalog of its domain database, and
   takes its process lock. This determines whether the process may run the endpoint, before anything has to be undone.
   Then the peer registry loads the known peers, the inbox and the outbox are initialized, and the
   `ExactlyOnceEndpointBuilder.OnClaimed` work runs. The endpoint begins to handle tessages. Last, the transport server
   starts.
2. **Announcing.** The endpoint announces its address to each declared `Discovery.IEndpointAddressAnnouncer`.
3. **Sending.** The router connects to the endpoints that the registry lists, except to the endpoint itself, because
   routes lead only to other endpoints. The delivery streams of the connections start, and load the undelivered tessages
   from the outbox.

**An endpoint has one transport server with one address,** for everything that it handles. So a registry can map an
`Endpoints.EndpointId` to one address. The server also responds to discovery queries, with the endpoint's name, its
`Endpoints.EndpointId` and its advertisement. The advertisement comes from the handler map, and contains all kinds of
tessages. `Endpoint.Address` is null until the endpoint listens.

## Readiness and waiting sends

When the start of an endpoint completes, only this endpoint has started. Other endpoints, in the same process or in
others, may not have been discovered yet, and can restart at any time. Two mechanisms handle this.
[Peers](../../Compze.Tessaging/dev_docs/peers.md#handler-availability-waiting-sends-and-readiness) describes them, and
the website page [Readiness and waiting sends](https://compze.net/docs/tessaging/readiness-and-waiting-sends.html)
explains how to use them:

- **Waiting sends.** A send waits until exactly one handler can be reached. A call that arrives at a process that is
  stopping or gone waits for the endpoint's next process. The handler-availability timeout is 30 seconds, unless it is
  set with `EndpointBuilder.SetHandlerAvailabilityTimeout`. When it expires, the exception shows whether the handler is
  known but down, whether no endpoint that handles the type has been discovered, or which endpoints conflict.
- **Readiness.** `IEndpoint.AwaitReadinessAsync` completes when the endpoint can reach a handler for each given type,
  that is, when a send wouldn't have to wait. An application awaits it after the start, usually before it accepts
  traffic. So the application waits once, instead of in its first calls. An orchestrator's readiness probe can use it
  too. It applies only to types with exactly one handler, and so not to tevents.

## The domain database

An exactly-once endpoint joins a domain database, which belongs to the domain and not to the endpoint. The data that the
endpoint's handlers change is in that database, and so are the endpoint's inbox and outbox. Therefore one transaction
can change both. Any number of endpoints can join a domain database.
[Storage](../../Compze.Tessaging/dev_docs/storage.md) describes all of this. The most important points for hosting are:

- **Each endpoint has its own tables,** whose names begin with the endpoint's name, such as `Backend_InboxTessages`. So
  the name is limited to a letter followed by letters, digits or underscores, with at most 28 characters.
- **The endpoint catalog lists the endpoints in the database,** and ensures that a name belongs to only one endpoint.
- **The process lock ensures that only one process at a time runs an endpoint.** It is a lock of a database session, so
  it is released when a process crashes, and the endpoint's next process can start immediately. If another process holds
  the lock, the start throws an `Exceptions.EndpointAlreadyRunningInAnotherProcessException` that names that process,
  unless the endpoint [hands over between
  processes](../../Compze.Tessaging/dev_docs/storage.md#handover-between-processes).
- **The lock is released last when the endpoint is disposed,** after its container. At that point, nothing in the
  process publishes to or sends through the domain database any more, and everything that the container held has been
  released, such as the table of a memory image state store. A stopped endpoint still holds the lock. So a host that
  starts the same endpoint again in the same process must dispose the old instance first.
- **Endpoints that start at the same time can create the shared tables at the same time.** A lock of the database server
  makes this safe across connections and processes.

## The engine: Tessaging without endpoints

Tessaging is also useful within a single container. An application can publish tevents to structure its internal flow,
and execute strictly local tueries and tommands through `Typermedia.ILocalTypermediaNavigatorSession`. Handlers then run
within the caller's transaction. There is no transport and no discovery, so there is nothing to host. The
**LocalTessagingEngine** provides this. It is registered in a container with one call:

```csharp
var builder = /* any Compze container builder */;
builder.Registrar.LocalTessagingEngine(engine => engine
   .RegisterTessageBusHandlers(handle => handle.BestEffortTevents
      .ForTevent((ISomethingHappenedTevent tevent) => ...))
   .RegisterTypermediaHandlers(handle => handle.Tueries
      .ForTuery((SomeTuery tuery) => ...)));
var container = builder.Build();
```

Endpoints use the same engine. So there is only one definition of what it does, and the same code can register an
application's handlers for a container without endpoints, a best-effort endpoint, and an exactly-once endpoint. All
handlers are registered in this call. After the container has been built, only observers can be added, through
`TessageBus.IDynamicTeventObservers`.

- **The engine must be stopped before its container is disposed,** with `ILocalTessagingEngine.StopAsync`. Observers run
  on background threads, and the stop waits for them.
- **An engine without endpoints can still store data.** A tevent store with a database works in the same way. The
  committed tevents of its taggregates are delivered only to the handlers and observers in this container.
- **Type ids are needed only for what is stored or sent.** Within a container, tevents are routed by their
  `System.Type`. A tevent store needs the type mappings of the domain, which the application declares with
  `RequireMappedTypesFromAssemblyContaining`.
- **An application that needs exactly-once tommands needs an endpoint,** even if it is a single process. The type of
  such a tommand declares a guarantee for delivery to other endpoints. If the sending endpoint handles the tommand
  itself, its handler runs immediately, within the sender's unit of work, unless it is deferred.

## Production hosting

`EndpointHost.Production.Create(containerFactory, environment)` creates a host. The factory returns a new container
builder for each endpoint. The environment declares how the endpoints discover each other:

- `EndpointBuilder.DiscoverEndpointsThrough` sets the registry that the endpoint reads.
- `EndpointBuilder.AnnounceAddressTo` adds an announcer to which the endpoint announces its address.
- `EndpointBuilder.ParticipateIn` does both, for a registry that is also an announcer.

If one endpoint needs another environment, for example with an additional announcer or a shared domain database,
register it with `EndpointHost.RegisterEndpoint(declaration, environment)`. This environment usually decorates the
host's.

An endpoint without a registry discovers nothing, and connects to no other endpoint. It still handles what others send
to it. The tommands that it handles itself don't need discovery, because they are never sent through the transport.

For processes on one machine, `SameMachine.InterprocessEndpointRegistry` is both the registry and the announcer. The
endpoints announce their generated addresses in it, and discover each other without any configuration. See [Processes on
one machine](https://compze.net/docs/tessaging/on-one-machine.html).

## Hosting in tests

`Testing.TestingEndpointHost`, in Compze.Tessaging.Hosting.Testing, builds the same declarations as production, each in
a clone of the test's root container. A test chooses the dependency injection container, the transport and, for
exactly-once endpoints, the database when it creates the host. The test can pass a container that it has built, and use
its pooled databases again after a restart. Or it can pass a container builder, and the host then owns the root
container.

- **Databases.** If a pool of test databases is registered in the root container, the named database of a declaration
  comes from that pool. `TestingEndpointHost.UseDatabasePerEndpointId` reserves a database for each endpoint id. So an
  endpoint that is started again with the same root container gets its previous database.
- **Discovery.** The host has its own interprocess registry. If a test depends on discovery, it can await
  `TestingEndpointHost.AwaitEndpointsHaveDiscoveredEachOtherAsync` after the start.
- **Waiting.** If there is no specific result that a test can await, `TestingEndpointHost.AwaitNoTessagesInFlightAsync`
  waits until no tessages are in flight. The test can then check that something hasn't happened, and continue to use the
  host. Disposing the host waits in the same way, and throws the background exceptions that the test hasn't awaited. If
  a test intentionally leaves work in flight, it can use
  `TestingEndpointHost.DisposeWithoutAwaitingTessagesInFlightAsync`.
- **Clients.** A test of a client uses the production class `Client.TypermediaClient` in its own container.

[The README of Compze.Tessaging.Hosting.Testing](../../Compze.Tessaging.Hosting.Testing/README.md) contains examples.
