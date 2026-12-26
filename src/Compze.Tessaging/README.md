# Compze.Tessaging

Type-routed messaging for the [Compze](https://github.com/mlidbom/Compze) framework, within one process and between processes.

## What is Compze?

Compze is a .NET framework for building expressive domains through **Teventive programming** and **Typermedia APIs**. [Learn more](https://compze.net/)

## What's in this package?

This package routes messages by their .NET types. Compze calls such a message a *tessage*. There are three kinds: tevents (events), tommands
(commands) and tueries (queries). A tessage is delivered to every handler whose subscribed type is compatible with its type.

You can use it in four ways:

- **In one process:** `LocalTessagingEngine(...)` registers the engine in a container. It needs no transport and no endpoint.
- **A best-effort endpoint,** declared with `BestEffortEndpointDeclaration`, also communicates with other endpoints. It stores nothing.
- **An exactly-once endpoint,** declared with `ExactlyOnceEndpointDeclaration`, also has an inbox, an outbox and durably stored known peers in a
  database. It sends tommands, and its tessages can be delivered exactly once.
- **A client:** `TypermediaClient` calls endpoints from a process that hosts none. It finds them through a registry, and waits for them, as an
  endpoint does.

For the documentation, see [Tessaging](https://compze.net/docs/tessaging/introduction.html) on compze.net.

### Type-routed messaging example

```csharp
registrar
  .ForTevent<IUserTevent>(userTevent => Console.WriteLine("User tevent"))
  .ForTevent<IUserRegistered>(userRegistered => Console.WriteLine("User registered"));
```

When you publish an `IUserRegistered` tevent, which inherits from `IUserTevent`, **both handlers** are called. You configure no routing.

## Installation

```shell
dotnet add package Compze.Tessaging
```

## Related packages

| Package | Description |
|---------|-------------|
| [Compze.Abstractions](https://www.nuget.org/packages/Compze.Abstractions) | Shared abstractions |
| [Compze.Teventive.TeventStore](https://www.nuget.org/packages/Compze.Teventive.TeventStore) | The tevent store implementation |
| [Compze.Tessaging.Hosting.Testing](https://www.nuget.org/packages/Compze.Tessaging.Hosting.Testing) | Testing support |

## Source and releases

Developed in [mlidbom/Compze.Tessaging](https://github.com/mlidbom/Compze.Tessaging), which releases it together with
Compze's other packages for tessaging and hosting, all at one version.

## License

Apache-2.0
