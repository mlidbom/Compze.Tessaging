# Tessaging

Tessaging is Compze's messaging library. It delivers each message to the handlers that are registered for it. The sender
and the handlers don't need to know about each other.

In Tessaging, the .NET type of a message determines everything about it: which handlers receive it, whether it can leave
its process, and what its delivery guarantees. Compze calls such a type-routed message a *tessage*. A *tevent* is a
type-routed event, a *tommand* a command, and a *tuery* a query. [Concepts](~/docs/concepts.md) defines these and Compze's
other terms.

- **No routing configuration.** There are no topic names, queue names or routing keys. A tessage goes to the handlers of
  its type. A subscriber to `IAccountTevent` receives every tevent whose type implements `IAccountTevent`, including types
  that are added long after the subscriber was written.
- **The type declares the guarantees.** The interfaces that a tessage's type implements declare whether it can leave its
  process, and whether its delivery is best-effort or exactly-once. Neither the sender nor the receiver configures this.
- **One programming model, from one process to many.** The same handler declarations work in a single process and in
  endpoints that communicate across processes. Moving a handler to another process is a deployment change, and the
  guarantees that its tessages declare still apply.

> [!NOTE]
> Compze's packages are pre-release: their APIs still change from one version to the next.

## The tessage kinds

| Kind | Meaning | Handled by |
|---|---|---|
| **tevent** | Something happened. | Every handler subscribed to a compatible type: none, one or many. |
| **tommand** | Do this. | Exactly one handler. |
| **tuery** | Return this. | Exactly one handler, which changes nothing. |

## Two ways to communicate

Tessaging supports two communication styles:

- **TessageBus:** asynchronous messaging. Code publishes tevents and sends tommands, and doesn't wait for handlers in other
  endpoints to run. These pages describe the TessageBus, and what the two styles have in common.
- **Typermedia:** request and response. The caller sends a tuery or a typermedia tommand, and waits for its result, as with
  a browsable web API. See [Typermedia](~/docs/typermedia/introduction.md).

A subsystem's *tapi* is its tessaging and typermedia API, as .NET types: the tommands and tueries it handles, the tevents
it publishes, and the values they contain. A tapi is declared in an assembly of its own, which the code that uses the
subsystem references.

## A first taste

A container registers the LocalTessagingEngine, with a handler for each tevent type of interest:

[!code-csharp[](in-one-process.cs#composing_the_engine)]

Publishing a tevent runs every handler whose subscribed type is compatible with the tevent's type:

[!code-csharp[](in-one-process.cs#publishing_independently)]

## The pages, in reading order

1. [Tessage types](tessage-types.md): how to declare tevents, tommands and tueries, and what their types guarantee.
2. [In one process](in-one-process.md): the LocalTessagingEngine, handlers, and publishing tevents.
3. [Observing tevents](observing-tevents.md): reacting to committed tevents, outside every transaction.
4. [Endpoints](endpoints.md): declaring, configuring and hosting endpoints that communicate with each other.
5. [Delivery guarantees](delivery-guarantees.md): what each guarantee means, ordering, and consistency.
6. [Ordering partitions](ordering-partitions.md) and [offline ordering partitions](offline-ordering-partitions.md):
   concurrent handling that preserves the order of related tessages.
7. [Scheduled tevents](scheduled-tevents.md): publishing a tevent at a later time.
8. [Nontransactional tommand handlers](nontransactional-tommand-handlers.md): work outside the database.
   [Execution policies](tommand-execution-policies.md), [handling attempts](tommand-handling-attempts.md) and
   [results](tommand-handler-results.md) describe the details.
9. [Processes on one machine](on-one-machine.md): an application of several processes, with no configuration.
10. [Readiness and waiting sends](readiness-and-waiting-sends.md): calls while endpoints start, stop and restart.
11. [Administering endpoints](administration.md): finding and retrying failed tessages.

## The packages

| Package | Contents |
|---|---|
| Compze.Tessaging.Abstractions | The tessage types, the publishing and sending interfaces, endpoint identities and navigation specifications: everything that a tapi needs. |
| Compze.Tessaging | The LocalTessagingEngine, endpoints, and the named-pipe and TCP transports. |
| Compze.DependencyInjection.Microsoft | A dependency injection container. There is a package for Autofac too. |
| Compze.Hosting | `EndpointHost`, and the `InterprocessEndpointRegistry`, through which endpoints on one machine discover each other. |
| Compze.Tessaging.PostgreSql | Storage for exactly-once endpoints, in a PostgreSQL database. Compze.Tessaging.MicrosoftSql and Compze.Tessaging.MySql do the same for SQL Server and MySQL. |
| Compze.TypeIdentifiers and Compze.TypeIdentifiers.DependencyInjection | The stable identities of the types that are sent between endpoints. |
