# Tessaging

This document introduces the code of Tessaging to a developer who is new to it: what Tessaging is, its consistency
model, the engine at its center, and the endpoints built around the engine. The website describes the same for users,
beginning with [Tessaging](https://compze.net/docs/tessaging/introduction.html). These documents explain one part each:

- [The tevent delivery model](tevent-delivery-model.md): how tevents are delivered, and what each guarantee means
- [Peers](peers.md): which peers an endpoint knows, and how it uses their advertisements
- [Storage](storage.md): the domain database, and what Tessaging stores in it
- [The wire protocol](the-wire-protocol.md): what the transports send
- [Compze hosting](../../Compze.Hosting/dev_docs/hosting.md): how endpoints are built and hosted, in production and in
  tests

## Tessaging, Typermedia and the TessageBus

In **Tessaging**, code communicates through *tessages*, messages that are routed by their .NET type. The type of a
tessage determines everything about it: its kind, its delivery guarantee, whether it is sent and handled in a
transaction, whether it can be sent to other endpoints, and whether its sender waits for it. The interfaces that the
type implements declare this (`TessageTypes/_TessageTypes..Interfaces.cs` in Compze.Tessaging.Abstractions). They also
determine which code delivers it.

There are two communication styles:

- **Typermedia** is request and response. It applies the principle of hypermedia, to navigate an API by following links,
  to .NET types. A caller executes **tueries** and **typermedia tommands**, waits for the typed results, and follows
  them to the next step.
- **The TessageBus** is asynchronous messaging. Handlers publish **tevents**, which any number of subscribers receive
  according to their type, and send **tommands**, which have exactly one handler. The sender doesn't wait for handlers
  in other endpoints.

The interfaces for the delivery guarantees are shared by both styles. A tevent is best-effort or exactly-once. A
TessageBus tommand is exactly-once or, for a handler that runs outside any transaction, at-least-once. A typermedia
tommand is at-most-once, or nontransactional.

## The consistency model

**After each unit of work, an endpoint is consistent, and not only eventually consistent.** Everything that the handling
of a tessage changes within the endpoint is committed in one transaction.

This applies to every endpoint, of both kinds. So the consistency of a system can be seen from two things alone: which
endpoints it has, and where and how each handler is registered. Comments in the code call this *the consistency law*.

- **Where a handler is registered, and how, determines its consistency:** whether it is in the endpoint that publishes
  or sends, and whether it is deferred, which is possible only in an exactly-once endpoint. The kind of a tessage
  determines something else: how many handlers it has, and whether it has a result.
- **Within the endpoint, handlers run immediately, in the same transaction.** The handlers of a tevent participate in
  the publisher's transaction. A tommand that the endpoint itself handles runs in the sender's unit of work. So all
  changes are committed together: to the domain's data, to query models, and to Tessaging's own tables. If a handler
  fails, everything rolls back.
- **A deferred tommand handler is an exception.** It is registered with
  `ExactlyOnceEndpointBuilder.RegisterDeferredTessageBusHandlers`, and never runs in its sender's unit of work. The
  endpoint stores the tommand in its own inbox, within the sender's transaction. The outbox, delivery streams and the
  transport aren't involved. After the commit, the endpoint handles the tommand in a unit of work of its own: exactly
  once, in the order in which the senders committed, and with retries according to the endpoint's retry policy. The
  endpoint is consistent after each of the two units of work. A nontransactional handler doesn't run in its sender's
  unit of work either. Use a deferred handler for work with several durable steps in one endpoint: the handler of each
  step sends the next step to the endpoint itself.
- **In another endpoint, changes become consistent eventually.** The type of the tessage declares the guarantee with
  which it is delivered. If the handler of an exactly-once tessage fails, the receiving endpoint retries it. The sender
  is never affected.
- **The kind of endpoint is independent of this.** Whether an endpoint is best-effort or exactly-once determines what is
  guaranteed for tessages between endpoints. Within a best-effort endpoint, which stores nothing itself, handlers still
  run immediately, in the sender's or publisher's unit of work.

The handler map of an endpoint instance never changes. So for this instance, a type of tommand is always handled
immediately, always deferred, or always sent to another endpoint. There are two ways to change the consistency of a
handler: to move it to another endpoint, or to defer it. Both are visible, in the topology or in the registration, and
both change the behavior of the system, for tevents and tommands alike. A type that implements
`TessageTypes.IStrictlyLocalTessage` can be handled only in the endpoint that sends it. The handler of any other tommand
can be moved, and its consistency then follows from where it is.

**What it costs.** A unit of work is one transaction, so the durations of all participating handlers add up. Each makes
it take longer and hold its locks longer. Locks are also held while an asynchronous handler awaits something. So the
endpoint is also a boundary for performance. If this costs too much, there are three solutions within the model, each
for a specific handler, and each visible in the code:

1. **Divide the endpoint.** Consistency then becomes eventual, exactly where you divide it. Endpoints are designed to be
   cheap: see [domains, endpoints and processes](#domains-endpoints-and-processes).
2. **Observe instead of participating,** for a reaction on which the endpoint's consistency doesn't depend.
3. **Send a tommand to another endpoint, or to a deferred handler,** if the work is a separate task. The other endpoint
   can exist only for such work.

**What isn't ensured.** The model applies to the handling of tessages. Tessaging ensures it completely for what it
controls: within an endpoint, nothing is handled eventually unless it is deferred, and each endpoint has its own tables.
But it can't control the domain's data. Code in one endpoint can still change tables that another endpoint considers its
own. In this respect, an endpoint is like an aggregate in DDD: a rule that the framework supports with its structure,
but can't enforce.

## The LocalTessagingEngine

The **LocalTessagingEngine** handles tessages within one container. Every application that uses Tessaging has one,
either directly or in an endpoint. For many applications, it is all of Tessaging that they need: they publish tevents to
structure the flow within a process, and use local navigation to structure the handling of requests. Handlers run in the
caller's context, as part of the call.

- **A container has exactly one.** Registering a second one throws an exception.
- **It isn't an endpoint.** It has no identity, no address, no peers and no advertisement. An endpoint is an engine with
  an identity and a transport: see [Endpoints](#endpoints).
- **It has no start.** It works as soon as the container has been built. Only observers run in the background.
- **It has one stop, which is final** (`LocalTessagingEngine.StopOperation`). The engine rejects units of work that
  begin to publish or send. It waits for those that have begun, and then until its observers have observed every
  committed tevent. If the engine itself fails, the same stop begins, and is forced.
- **An endpoint adds its own phases to the stop of its engine** (`_private.IEndpointLifecycle`,
  `LocalTessagingEngine.AttachEndpointLifecycle`). Before the engine's own phases, they stop everything that is
  connected to other endpoints. After them, they settle who owns the process lock. So `IEndpoint.StopAsync`,
  `IEndpoint.Stopped` and the stop after a fatal failure belong to the engine. Each guarantee about a stop is
  implemented once, for endpoints and for containers without one. The endpoint can't simply stop itself and then the
  engine. Nearly every fatal failure of an endpoint occurs in its router, inbox, transport or process lock, and those
  must then be stopped first.

The engine has four parts:

1. **The handler map** contains all registered handlers.
2. **The executors** run the handlers.
3. **The interfaces for the application** are the publishers and navigators that application code gets from the
   container.
4. **The observation of tevents** runs outside every transaction.

### The handler map

`HandlerRegistration.TessageHandlerMap` maps each tessage type to its handlers. It is created when the container or the
endpoint is built, and never changes.

- **Any number of handlers can subscribe to a tevent.** A published tevent runs every handler whose subscribed type is
  compatible with its type.
- **Each tuery type and each tommand type has exactly one handler.** Registering a second one throws an exception.
- **The advertisement of an endpoint is derived from it.** It contains the type ids of all remotable types that the
  endpoint handles or subscribes to, and is computed once. So it can change only when a new endpoint is built, as after
  a restart.

### The executors

`_private.TessageHandlerExecutor` runs handlers for the engine:

- **A tevent** runs all matching handlers, in one unit of work. They commit together or are retried together, so a
  tevent is never handled only partly.
- **A tommand** runs its handler in a unit of work. The handler can get the `UnitOfWork.IUnitOfWorkResolver`.
- **A tuery** runs its handler in a scope. The handler can get the `Abstractions.IScopeResolver`.

The interfaces for the application, the inbox, and the dispatcher of best-effort tevents use this class. Two others
exist:

- **`_private.TypermediaHandlerExecutor`** runs the handlers of the tueries and typermedia tommands that an endpoint
  serves, for calls from other endpoints and clients, and for calls that the endpoint makes to itself. It adds what such
  a call requires: a deadline, a cancellation, and a classification of failures. If the database selects a tommand's
  transaction as the victim of a deadlock, it runs the handler again, up to five times in total.
- **`AtLeastOnce.NonTransactionalTommandRunner`** runs nontransactional tommand handlers: see [the tommand
  runner](storage.md#the-tommand-runner).

If a tuery or tommand without a handler reaches the handler map, it throws an `Exceptions.NoHandlerException`. A send to
other endpoints throws other exceptions, usually after its timeout: see [peers](peers.md#waiting-sends).

### The interfaces for the application

Application code never uses the engine's classes directly. It uses these interfaces. The last four require an endpoint
or a client:

| To do this | Use | Requires |
|---|---|---|
| Publish a tevent in the current unit of work | `TessageBus.IUnitOfWorkTeventPublisher` | An ambient transaction, which is asserted |
| Publish a tevent in its own unit of work | `TessageBus.IIndependentTeventPublisher` | No ambient transaction, which is asserted |
| Execute strictly local tueries and tommands in the current session | `Typermedia.ILocalTypermediaNavigatorSession` | |
| Execute strictly local tueries and tommands independently | `Typermedia.IIndependentLocalTypermediaNavigator` | |
| Send a TessageBus tommand in the current unit of work | `TessageBus.IUnitOfWorkTommandSender` | An exactly-once endpoint |
| Send a TessageBus tommand in its own unit of work | `TessageBus.IIndependentTommandSender` | An exactly-once endpoint |
| Navigate the typermedia of endpoints, from an endpoint | `Typermedia.IRemotableTypermediaNavigator` | An endpoint of either kind |
| Navigate the typermedia of endpoints, from outside any endpoint | `Client.TypermediaClient` | A registry that lists the endpoints, or their addresses |

The prefix of a name shows the context that all members of the interface require. `UnitOfWork…` means that there is a
unit of work. `Independent…` means that there is none, which these interfaces assert. See [the document on units of
work](https://github.com/mlidbom/Compze.Infrastructure/blob/main/src/Compze.UnitOfWork/dev_docs/unit-of-work.md).

Every published tevent runs the subscribed handlers in the same container, within the publisher's unit of work. Its type
determines whether it is also sent to other endpoints. The publisher is the same in both cases: see [the tevent delivery
model](tevent-delivery-model.md).

### Observing tevents

An observer only gets tevents, and doesn't participate. It is the only thing within an endpoint that isn't part of the
consistency model.

- **Observers get only committed tevents.** A tevent is queued for its observers when its unit of work commits. An
  observer never gets a tevent from a unit of work that rolled back.
- **They run on background threads** (`_private.TeventObservationDispatcher`). A failing or slow observer never affects
  the publisher. Each observer has its own queue, so it gets tevents in order.
- **Their failures are reported.** They are logged, and the disposal of an endpoint or a testing host throws them. The
  testing host also waits for the observers before it reports that no tessages are in flight, so a test can't pass while
  they still have work.
- **A stop also rejects what an observer publishes while the observers finish.** By then, an endpoint has already
  stopped delivering. So such a tevent would reach no other endpoint, and nobody would notice. An observer that
  publishes must be ended before the stop, with `IDynamicTeventObservation.EndAsync`.

Observers are registered with a separate method, `ILocalTessagingEngineBuilder.ObserveTevents`, so that the difference
is visible in the code. [The tevent delivery model](tevent-delivery-model.md#observetevents-observation) describes
everything that an observer can rely on.

## Building an engine

Everything in an engine is declared through its **builder**, in one place. Only dynamic observers can be created later,
with `TessageBus.IDynamicTeventObservers`.

**All registration methods work in the same way.** They take a callback, which gets a registrar, and return the builder:

```csharp
ILocalTessagingEngineBuilder RegisterTessageBusHandlers(Action<ITessageBusHandlerRegistrar> register);
ILocalTessagingEngineBuilder RegisterTypermediaHandlers(Action<ITypermediaHandlerRegistrar> register);
ILocalTessagingEngineBuilder ObserveTevents(Action<ITeventObservationRegistrar> observe);
```

`Engine.ILocalTessagingEngineBuilder` is the builder for a container without endpoints. `Endpoints.EndpointBuilder`
implements it too, and has methods of its own that return an `Endpoints.EndpointBuilder`, so that calls can be chained.
So one method that takes an `Engine.ILocalTessagingEngineBuilder` can register an application's handlers for both.

A registrar can be used only within its callback. So no code can keep a registrar and change the engine later. After the
build, every attempt to register something throws an exception.

There is one registrar for each communication style: one for tevents and TessageBus tommands, and one for tueries and
typermedia tommands. Each has a member for each kind of tessage. The type of the tessage determines its kind and its
guarantee, so the methods of a registrar differ only in the parameters of the handler:

```csharp
container.Registrar.LocalTessagingEngine(engine => engine
   .RegisterTessageBusHandlers(handle =>
   {
      handle.ExactlyOnceTevents.ForTevent(async (IAccountTevent tevent, IUnitOfWorkResolver unitOfWork) => ...);
      handle.ExactlyOnceTommands.ForTommand(async (DeactivateAccount tommand, IUnitOfWorkResolver unitOfWork) => ...);
   })
   .RegisterTypermediaHandlers(handle =>
   {
      handle.Tueries.ForTuery((GetAccountTuery tuery, IScopeResolver scope) => ...);
      handle.Tommands.ForTommand((Register tommand, IUnitOfWorkResolver unitOfWork) => new RegistrationResult(...));
   })
   .ObserveTevents(observe => observe
      .ForTevent((IAccountTevent tevent) => ...)));
```

**Type mappings aren't declared on this builder.** Each component declares which assemblies' mappings it needs where it
is registered, with `registrar.RequireMappedTypesFromAssemblyContaining<T>()`. The container composes one type map from
all these declarations. Stores use it, and endpoints use it for what they send.

**Stores register handlers in the same way.** The tevent store's `HandleTaggregate` and the document db's
`HandleDocumentType` register their handlers with the same registrars, before the build.

The same registrations work in a container without endpoints, a best-effort endpoint and an exactly-once endpoint, as
long as the endpoint can honor the guarantees of the types.

## Synchronous and asynchronous calls

Every method that publishes, sends or executes has a synchronous and an asynchronous form: `Publish` and `PublishAsync`,
`Send` and `SendAsync`, `Execute` and `ExecuteAsync`, `Get` and `GetAsync`, `Post` and `PostAsync`. Every kind of
handler can also be registered in a synchronous and an asynchronous form.

- **A synchronous call runs only handlers that were registered in their synchronous form.** They run on the calling
  thread. To wait for an asynchronous handler there would require a free thread-pool thread, and the call could hang
  while the thread pool is busy. If a handler was registered in its asynchronous form, the call throws an exception
  before any handler runs. The message says to use the asynchronous call, or to register the synchronous form. Only the
  form of the registration counts, and not whether the handler's task happened to be complete. So the call always fails
  in the same way.
- **An asynchronous call runs both.**
- **The synchronous calls are synchronous down to the database.** The outbox rows of an exactly-once tevent, the outbox
  or inbox rows of a tommand, and the binding of a tommand to its receiver are all executed on the calling thread. The
  rows, the transaction and the order are the same as in the asynchronous form. On PostgreSQL, no command contains
  several statements, because Npgsql would send the second one from a thread-pool thread.
- **The administration is only asynchronous.** So is awaiting readiness.

In an asynchronous unit of work, the ambient transaction flows across each `await`. So its locks are held while a
handler awaits something. This is part of [what consistency costs](#the-consistency-model). The three solutions there
apply. A handler never becomes less transactional to avoid it.

Taggregates of Compze.Teventive publish tevents synchronously, from constructors and methods. The store publishes each
immediately, with `Publish`, also exactly-once tevents. So a participating handler of a taggregate's tevents must be
registered in its synchronous form.

## Domains, endpoints and processes

These three concepts are independent of each other:

- **A domain, or subdomain,** has a database and a model. **A database belongs to a domain, and never to an endpoint.**
  It contains the domain's aggregates, query models and stores. The designers of the domain decide how its endpoints
  share them. Tessaging isn't involved in this.
- **An endpoint** is a unit of consistency and handling within a domain. It has its own container, engine, handler map,
  identity and address, and its own tables for Tessaging. In a large domain, an endpoint can be like a microservice,
  with almost no knowledge of the rest. It declares its own type mappings. So moving it to another process is only a
  matter of deployment. **A domain can have any number of endpoints, and a new one takes only a few lines of code.**
- **A process** is only a matter of deployment. The endpoints of a domain can be distributed among several processes,
  and one process can host endpoints of several domains. There is one restriction: **an exactly-once endpoint runs in
  only one process at a time.** If a second process starts it, the start fails, or the first process hands the endpoint
  over to it: see [the process lock](storage.md#the-process-lock). There is no failover to a second process that is
  already running.

A **host** (`Compze.Hosting.EndpointHost`) is optional. It controls the lifecycles of several endpoints in one process,
and does nothing that an endpoint can't do alone. Endpoints in the same host communicate through their transports,
exactly as endpoints in different processes do.

## Tessaging's tables in the domain database

An exactly-once endpoint writes to its outbox in the same transaction in which the sending unit of work changes the
domain's data, and to its inbox in the same transaction in which the handling unit of work changes it. This is possible
only because all of it is in the **same database**. Each endpoint has its own tables for its inbox, its outbox and its
known peers. Their names begin with the endpoint's name. All endpoints in the database share the tables of the domain:
the type id interner, the tevent store, the document db and the endpoint catalog. The catalog ensures that endpoint
names are unique, and the process lock that only one process at a time runs an endpoint. A best-effort endpoint has no
database, and nothing of this. The consistency model applies to it in the same way. [Storage](storage.md) describes all
of it.

## Endpoints

An **endpoint** is an engine with an identity and a transport. It has an `Endpoints.EndpointId`, which stays the same
across restarts, one transport server with one address, discovery, a router, and known peers. The two kinds
(`Compze.Tessaging.Endpoints`) differ in **what they guarantee for tessages between endpoints**:

- **`BestEffort.BestEffortEndpoint`** has no database. It stores its known peers in memory, until its process ends. It
  has a queue in memory for each peer, which isn't tied to a connection, contains at most 10,000 best-effort tevents,
  and can be turned off for a peer with `EndpointBuilder.DoNotQueueTeventsFor`. With `EndpointBuilder.RequirePeers`, it
  holds tevents for a peer that hasn't been discovered yet. The engine's executor runs the handlers of arriving tevents.
- **`ExactlyOnce.ExactlyOnceEndpoint`** has all of this, and more in the domain database: an inbox, which deduplicates
  and retries; an outbox, with an exactly-once, in-order delivery stream for each peer; exactly-once tevents that are
  held for required peers; and stored known peers. It also provides `TessageBus.IUnitOfWorkTommandSender` and
  `TessageBus.IIndependentTommandSender`.

Both kinds publish and receive best-effort tevents, and serve and call typermedia, in the same way. Only an exactly-once
endpoint can publish and receive exactly-once tevents, and send and handle TessageBus tommands. If a type requires a
guarantee that the endpoint can't honor, an exception is thrown. The guarantee is never weakened silently.

**How a tessage is delivered depends on its type, and on where its handler is:**

- If the endpoint itself handles a tommand, the handler runs immediately, in the sender's unit of work, without any
  delivery. If the handler is deferred or nontransactional, the tommand is stored in the endpoint's own inbox, and
  handled after the sender's commit.
- If another endpoint handles it, it is delivered through the outbox.
- If the endpoint itself handles a tuery or typermedia tommand that it sends with
  `Typermedia.IRemotableTypermediaNavigator`, `_private.TypermediaLoopback` executes it in the same way as a call from
  another endpoint, but without the transport.

`Client.TypermediaClient` is for a program that calls the typermedia of endpoints, and isn't an endpoint itself. It has
a navigator and a transport client, and no server. It discovers the endpoints through a registry. Its navigator behaves
like that of an endpoint: a call waits for its endpoint, also while a new process replaces the current one.

An endpoint's parts are registered openly, in one place (`Endpoints.EndpointBuilder`). What can be chosen is set with
the methods of `ExactlyOnce.ExactlyOnceEndpointBuilder` or `BestEffort.BestEffortEndpointBuilder`. See [endpoint
declarations](endpoint-declarations.md#the-build).

### One router, one advertisement

Each endpoint has one router (`Routing.TessagingRouter`). It adds delivery to `Routing.TypermediaRouter`, which is also
the base class of the router of a `Client.TypermediaClient`. The router has one connection for each
`Endpoints.EndpointId`. The advertisements of the peers determine the routes. A tevent matches a subscription if its
type is assignable to the subscribed type. For all other kinds, the type must be exactly the same. Several connected
endpoints can handle a type that must have a single handler, such as when one endpoint replaces another. Discovering
them causes no failure, and the router never chooses one of them silently. A send waits until only one of them is
connected. If the handler-availability timeout expires first, it throws an exception that names them. This applies to
tueries, typermedia tommands and TessageBus tommands. A call that is addressed to one of the endpoints doesn't wait.

Discovery needs only one query. Every endpoint responds to it through its transport server, with its name, its
`Endpoints.EndpointId` and its advertisement, which contains all kinds of tessages.

Routes lead only to other endpoints. An endpoint never sends anything to itself through the transport, so its router has
no connection to itself.

### Known peers and administration

An endpoint stores the identity and the latest advertisement of every peer that it discovers, in memory or in its
database. They determine who gets a tevent, to whom a tommand is bound, for which peers tevents are queued, and whether
a send must wait. If a peer's new advertisement lacks earlier types, the undelivered tessages of these types are
stranded, which is logged. See [peers](peers.md).

For observing and administering an endpoint, there are:

- **The known peers** (`Peers.IKnownPeers`), which can only be read. There is no operation to remove a peer that no
  longer exists, and to decide what happens to the tessages for it: see [removing known
  peers](peers.md#removing-known-peers-not-implemented).
- **Readiness** (`IEndpoint.AwaitReadinessAsync`), which completes when the endpoint can reach a handler for each given
  type, so that the application can begin to accept traffic.
- **The administration of the endpoint** (`Administration.ITessagingAdministration`), within its own process. It lists
  the tessages that are marked failed, and retries them, through a typermedia API
  (`Administration.IAdministrationNavigator`). It also publishes administration tevents, such as
  `Administration.ITessageHandlingAttemptFailed` and `Administration.ITessageMarkedFailed`, to observers that are
  registered with `EndpointBuilder.ObserveAdministrationTevents`. This is the first increment of [the administration
  bus](TODO/tessaging-administration-bus.md). The plan is a separate bus beside that of the application, which shares
  nothing with it.

The counterpart of readiness is *quiescence*: an awaitable that completes when no endpoint of the application has any
work in flight that a stop would lose. It isn't built. It is planned as [increment 5 of the administration
bus](TODO/tessaging-administration-bus.md#quiescence). Until then, only the testing host can wait for this, with its
tracker of the tessages in flight.

## What can be configured

These choices are parameters. They aren't plugins:

- **What to build:** a best-effort endpoint, an exactly-once endpoint, or only the engine.
- **The transport:** named pipes or TCP. Both use the same transport server and client.
- **The domain database of an exactly-once endpoint.** There is a separate method for each database engine, such as
  `MsSqlDomainDatabase(...)`. So the compiler ensures that its parts belong together.
- **How the endpoint relates to others:** `EndpointBuilder.ParticipateIn`, `EndpointBuilder.DiscoverEndpointsThrough`,
  `EndpointBuilder.AnnounceAddressTo`, `EndpointBuilder.RequirePeers` and `EndpointBuilder.DoNotQueueTeventsFor`.
- **The dependency injection container,** independently of everything else.

**There is no way to add another communication style.** Magnus decided on 2026-07-17 that there will never be a third
one beside Typermedia and the TessageBus. So every endpoint has both, and nothing in an endpoint is built to be
independent of them.

## Lifecycle and topology

Each endpoint controls its own lifecycle. `IEndpoint.StartAsync` listens, then announces the address, and then starts to
send. `IEndpoint.StopAsync` retracts the address, stops sending, and stops listening. Disposal does this too, if the
endpoint hasn't stopped yet. A normal stop loses no calls: see [how an endpoint stops serving its
callers](how-an-endpoint-stops-serving-its-callers.md).

Because of this order, an announced address is always one on which the endpoint listens, whichever processes the
endpoints run in. There is no order between endpoints, on purpose, also not within a host. So nobody has to ensure that
endpoints start in a certain order. An application that wants to wait at its start awaits readiness. Waiting sends cover
the time in which an endpoint restarts. For tevents, there are the queues for disconnected peers and
`EndpointBuilder.RequirePeers`. See [peers](peers.md).

**An endpoint is identified by its `Endpoints.EndpointId`, and never by its address.** At each start, it listens on a
new address, and announces it in a registry:

- **With named pipes,** the address is a new pipe name.
- **With TCP,** the endpoint listens at the IP address that the environment passes to `TcpEndpointTransport`, on a port
  that the operating system chooses.

So an address belongs to one instance of the endpoint. On one machine, `SameMachine.InterprocessEndpointRegistry`
distributes the addresses without any configuration. Across machines, `AcrossMachines.NetworkEndpointRegistry` does,
through a registry server.

An endpoint can't listen on a configured port yet. This would be needed for a deployment with a stable host name and
port, DNS or a load balancer, in which a firewall rule can name the port, and discovery uses a fixed list of addresses:
see [TCP transport and discovery across machines](TODO/tcp-transport-and-discovery-across-machines.md).

**The router continuously compares its connections with the registry.** So it follows endpoints that appear, disappear
and restart. It does so immediately if the registry signals a change, and otherwise after at most a second. A fixed list
of addresses never changes, but a process that starts, or is replaced, at one of them is discovered there. [How
endpoints are discovered](how-endpoints-are-discovered.md) explains how this works, and why delivery stays exactly-once
and in order. For the use on one machine, see [Processes on one
machine](https://compze.net/docs/tessaging/on-one-machine.html). An endpoint behaves in the same way whether its peers
are in the same process, on the same machine, or on another one.

## Testing

Tests host real endpoints, with production's registry, transports and databases. The databases come from a pool, and are
used only by the test. Nothing is mocked. The testing host passes each endpoint what is specific to tests when it builds
it: the tracker of the tessages in flight, the pooled database, and the transport. The transport, the database engine
and the dependency injection container come from the test matrix. When the testing host is disposed, it waits until the
tracker reports that no tessages are in flight, which includes tevents that wait for observers. It then throws the
background exceptions that no assertion has observed. So a test can't pass while work is still in flight. See [Compze
hosting](../../Compze.Hosting/dev_docs/hosting.md#hosting-in-tests).

The specifications are in these projects:

- `test/Compze.Tessaging.Specifications`: Tessaging through its public API.
- `test/Compze.Tessaging.IntegrationSpecifications`: endpoints that communicate with each other, known peers, readiness,
  and endpoints in several processes.
- `test/Compze.Tessaging.InternalSpecifications`: what can be specified only with access to the internals.
- `test/Compze.Tessaging.Tests.Infrastructure`: the fixtures that they share.
