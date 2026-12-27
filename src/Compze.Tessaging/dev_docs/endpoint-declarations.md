# Endpoint declarations

This document explains how an endpoint is declared and built: the declaration class, the identity type, the environment,
and what a host does with them. The last section explains the reasons for this design. [Compze
hosting](../../Compze.Hosting/dev_docs/hosting.md) explains what an endpoint and a host are, and how they run. The
website describes the same for users, in [Endpoints](https://compze.net/docs/tessaging/endpoints.html).

## The three parts

Creating a running endpoint always involves three parts:

| Part | Type | What it defines or produces | Who writes it |
|---|---|---|---|
| The **declaration** | A class that inherits from `ExactlyOnceEndpointDeclaration<TIdentity>` or `BestEffortEndpointDeclaration<TIdentity>` | What the endpoint is: its identity, its handlers, and how it treats other endpoints | The application, once for each endpoint |
| The **environment** | A class that implements `Endpoints.IEndpointEnvironment` | Where the endpoint runs: its transport, how it discovers others, and its domain database | The deployment, once |
| The **build** | `declaration.Build(containerBuilder, environment)` | An endpoint that can be started | Compze. A host calls it for you. |

The same declaration can be built in any environment. Production, the tests, and tests with several processes all build
the same declaration class. So they all host the same endpoint.

```csharp
class AccountManagementEndpointDeclaration : ExactlyOnceEndpointDeclaration<AccountManagementEndpointDeclaration>, IEndpointIdentity
{
   public static string Name => "AccountManagement";
   public static EndpointId Id { get; } = new(Guid.Parse("..."));

   protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMyDomainTypeMappings();

   protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => handle
      .ForTevent(async (IAccountTevent tevent, IUnitOfWorkResolver unitOfWork) => ...);
}

var host = EndpointHost.Production.Create(CreateContainerBuilder, new ProductionEnvironment());
var endpoint = host.RegisterEndpoint(new AccountManagementEndpointDeclaration());
```

A declaration isn't the running endpoint. You can create it without a container, and it has no lifecycle. It can be
built any number of times: each restart, and each host, builds another instance of the endpoint from it.

## Identity is a type: `IEndpointIdentity`

The identity of an endpoint consists of its `IEndpointIdentity.Name`, for humans, and its `IEndpointIdentity.Id`, which
never changes. A type that implements `Endpoints.IEndpointIdentity` provides both as `static abstract` members:

```csharp
public interface IEndpointIdentity
{
   static abstract string Name { get; }
   static abstract EndpointId Id { get; }
}
```

The base classes of declarations have the identity as their type parameter `TIdentity`, and read `TIdentity.Name` and
`TIdentity.Id` in their constructor. C# can access `static abstract` members only through a type parameter, and that is
the only reason for it. **Usually the declaration is its own identity,** as in the example above. The type argument is
then the class itself.

Because the compiler checks the identity:

- **It is defined in one place.** Code refers to it through a symbol, for example
  `RequiredPeers => [StatisticsEndpointDeclaration.Id]`. Strings and `Guid`s that are repeated wherever an endpoint is
  composed or referred to could begin to differ.
- **It can be renamed with a refactoring tool,** which finds every reference.
- **A declaration class is one endpoint.** Two instances of a declaration are two builds of the same endpoint. The
  specifications of restarts, and of the rule that an endpoint runs in one process at a time, use this. They register
  the same declaration in two hosts, and the process lock rejects the second one.

### Standalone identity types

If code that doesn't have the declaration must refer to the endpoint, for example in another process, make the identity
a small class of its own. Declarations then use it as their `TIdentity`. The tests that use several processes do this,
in `test/Compze.Tests.SameMachine.EndpointHostProcess`:

- `EndpointHostProcessEndpointIdentity` is the identity of several declarations. The process hosts an exactly-once
  endpoint or a best-effort one, as the specification requires, but always with the same identity.
- `SpecificationProcessEndpointIdentity` is the identity of an endpoint in the process of the specification. The hosted
  process declares `RequiredPeers => [SpecificationProcessEndpointIdentity.Id]`. So it requires an endpoint in another
  process through a symbol that the compiler checks.

An assembly that contains only identity types references almost nothing, because they contain only data. A future
description of all endpoints of a system could consist of such types.

### The name of an exactly-once endpoint is part of its table names

The name is the prefix of the endpoint's tables in the domain database, for example in
`AccountManagement_InboxTessages`. So it must be a letter followed by letters, digits or underscores, with at most 28
characters: see [storage](storage.md#each-endpoint-has-its-own-tables-with-a-prefix). Otherwise, building the endpoint
throws an exception. `Hosting.Given_an_exactly_once_endpoint_declaration` specifies this.

## What a declaration declares

A declaration overrides members of its base class. By default they do nothing, so it overrides only what its endpoint
uses.

**Properties:**

| Override | Meaning | Endpoint |
|---|---|---|
| `EndpointDeclaration.RequiredPeers` | The endpoints that this endpoint requires. Each time it starts, it holds everything that it publishes for each of them, until it discovers that endpoint. | both |
| `EndpointDeclaration.UnqueuedPeers` | The endpoints for which no best-effort tevents are queued while they are disconnected. An exactly-once endpoint can list a peer both here and in `EndpointDeclaration.RequiredPeers`. | both |
| `EndpointDeclaration.HandlerAvailabilityTimeout` | How long a send without a route waits for one before it throws. | both |
| `ExactlyOnceEndpointDeclaration.RetryPolicy` | How long the endpoint retries a tessage whose handling fails. | exactly-once |

**Registration methods.** There is one for each kind of handler. Each gets a registrar that accepts only this kind:

| Override | Registrar | Endpoint |
|---|---|---|
| `RegisterExactlyOnceTommandHandlers` | `TessageBus.IExactlyOnceTommandHandlerRegistrar` | exactly-once |
| `RegisterDeferredTommandHandlers` | `TessageBus.IDeferredTommandHandlerRegistrar` | exactly-once |
| `RegisterNonTransactionalAtLeastOnceTommandHandlers` | `AtLeastOnce.INonTransactionalAtLeastOnceTommandHandlerRegistrar` | exactly-once |
| `RegisterExactlyOnceTeventHandlers` | `TessageBus.IExactlyOnceTeventHandlerRegistrar` | exactly-once |
| `RegisterBestEffortTeventHandlers` | `TessageBus.IBestEffortTeventHandlerRegistrar` | both |
| `RegisterTypermediaTommandHandlers` | `Typermedia.ITypermediaTommandHandlerRegistrar` | both |
| `RegisterNonTransactionalTypermediaTommandHandlers` | `Typermedia.INonTransactionalTypermediaTommandHandlerRegistrar` | both |
| `RegisterTueryHandlers` | `Typermedia.ITueryHandlerRegistrar` | both |
| `ObserveTevents` | `TessageBus.ITeventObservationRegistrar` | both |
| `ObserveAdministrationTevents` | `Administration.IAdministrationTeventObservationRegistrar` | both |
| `RegisterComponents` | `Abstractions.IComponentRegistrar`, the registrar of the container itself | both |

**A best-effort endpoint has no methods for exactly-once handlers.** It has no mechanisms for exactly-once delivery. So
in most cases, code that registers an exactly-once handler in it doesn't compile. The type system can't express every
case, because a subscription can determine its guarantee through a wrapper type, which no generic constraint can check.
The registration asserts these. Building the endpoint also checks the complete handler map.

**The general method `Declare`** gets the endpoint's builder, an `ExactlyOnce.ExactlyOnceEndpointBuilder` or a
`BestEffort.BestEffortEndpointBuilder`. It is for everything that has no method of its own, mainly stores. The tevent
store's `RegisterTeventStore().HandleTaggregate<...>()` and the document db's
`RegisterDocumentDb().HandleDocumentType<...>()` are extension methods on the builder, in their own packages. The base
classes of declarations have no knowledge of them.

## The environment: `IEndpointEnvironment`

The environment contains everything that depends on the deployment. A declaration contains none of it, on purpose:

```csharp
public interface IEndpointEnvironment
{
   void Configure(EndpointBuilder endpointBuilder);
   void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder);
}
```

- **`IEndpointEnvironment.Configure`** declares the transport, and how the endpoint discovers others and announces
  itself, with `EndpointBuilder.ParticipateIn`, `EndpointBuilder.DiscoverEndpointsThrough` and
  `EndpointBuilder.AnnounceAddressTo`.
- **`IEndpointEnvironment.ConfigureDomainDatabase`** declares which domain database an exactly-once endpoint joins: the
  engine and the connection string, with `MsSqlDomainDatabase(...)`, `PgSqlDomainDatabase(...)` or
  `MySqlDomainDatabase(...)`. It isn't called for a best-effort endpoint, which stores nothing.

A host has one environment, which applies to every declaration that is registered without another one. A production host
gets it as an argument of `EndpointHost.Production.Create(containerFactory, environment)`. `Testing.TestingEndpointHost`
creates its own. This contains the transport and the domain database that the test passed, the host's private
interprocess registry, and the tracker of the tessages in flight.

### An environment for one endpoint

If an endpoint needs another environment than the others in its host, register it with
`RegisterEndpoint(declaration, environment)`. The host's environment is public (`EndpointHost.Environment`), so the
other one can be a decorator. It implements `Endpoints.IEndpointEnvironment`, calls the host's environment, and adds or
changes only what differs:

```csharp
//The testing host's environment, plus announcing to one more registry:
class AdditionalAnnouncerEnvironment(IEndpointEnvironment environment, IEndpointAddressAnnouncer additionalTarget) : IEndpointEnvironment
{
   public void Configure(EndpointBuilder endpointBuilder)
   {
      environment.Configure(endpointBuilder);
      endpointBuilder.AnnounceAddressTo(additionalTarget);
   }

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) => environment.ConfigureDomainDatabase(endpointBuilder);
}
```

In the same way, an environment can replace only the database, so that several endpoints join one domain database
(`SharedDomainDatabases.Given_two_exactly_once_endpoints_joined_to_one_domain_database`). An incomplete environment can
be used to specify what happens when a declaration is missing (`Hosting.Given_two_best_effort_endpoints`).

## The build

`declaration.Build(containerBuilder, environment)` always does the following, in this order:

1. It creates the `Endpoints.EndpointBuilder` for the kind of endpoint, on the new container builder.
2. It calls `IEndpointEnvironment.Configure` and, for an exactly-once endpoint,
   `IEndpointEnvironment.ConfigureDomainDatabase`.
3. It applies the properties and registration methods that both kinds of declarations have.
4. For an exactly-once endpoint, it applies the retry policy and the registration methods that only this kind has.
5. It calls `Declare` with the builder.
6. It completes the build. It throws an exception that names what is missing if the transport or the domain database
   hasn't been declared. It registers the endpoint's own components, and builds the container. It composes the type map,
   and checks that the container can supply what the handlers depend on, and that every advertised type can be routed.
   After the build, all methods of the builder throw exceptions.

`EndpointHost.RegisterEndpoint` does this in the host's environment, with a new container builder from the host's
factory. An endpoint doesn't need a host, because `Build` is public on `ExactlyOnce.IExactlyOnceEndpointDeclaration` and
`BestEffort.IBestEffortEndpointDeclaration`.

## The reasons for this design

- **Why a class, and not a callback.** If each place that hosts an endpoint passes its name, id and handlers to a
  `Build` method, each place defines the endpoint again. The definitions then begin to differ. This happened with an
  earlier version of Compze: production declared required peers, and the tests worked around the order of discovery
  instead. In production, two endpoints shared a domain database, and in the tests, each had its own. With a declaration
  class, production and the tests use the same definition, and only the environments can differ.
- **Why the compiler checks the identity.** Names and ids as literals begin to differ, can't be renamed by a tool, and
  give a reference such as `EndpointDeclaration.RequiredPeers` nothing to refer to. With `static abstract` members,
  every reference is a symbol, and the type system ensures that one declaration is one endpoint.
- **Why the environment is separate.** The transport, discovery and the database differ between deployments, while the
  endpoint stays the same. The testing host shows this: it hosts production's declarations in a completely different
  environment. If the declaration contained these choices, each deployment would need its own version of it.
- **Why there is a registrar for each kind of handler.** A method that gets a registrar for only one kind can't register
  a handler of the wrong kind. The type system ensures this where it can, and an assertion where it can't. The builders
  provide the same registrars, through `TessageBus.ITessageBusHandlerRegistrar` and
  `Typermedia.ITypermediaHandlerRegistrar`, and directly for deferred handlers, nontransactional handlers and observers.
- **Why there is a general method `Declare`.** The tevent store and the document db are independent packages. No
  endpoint has to use them, and the base classes must not reference them. Their methods are extension methods on the
  builder, so the base classes can't have a method for each of them. They provide the whole builder instead, in one
  method that is called last.
