# Compze.Tessaging.Abstractions

The types from which an application's tessages derive, for the [Compze](https://github.com/mlidbom/Compze) framework.

## What is Compze?

Compze is a .NET framework for building expressive domains through **Teventive programming** and **Typermedia APIs**. [Learn more](https://compze.net/)

## What's in this package?

A **tessage** is a message that is routed by its .NET type. The interfaces that the type implements declare its kind, its delivery guarantee, whether
it is handled in a transaction, whether it can leave its process, and whether its sender waits for it to be handled. This package contains these
interfaces, and everything else that a **tapi** needs. A tapi is the assembly that contains a subsystem's tessages and the values in them. The code that
communicates with the subsystem references it.

- **The tessage kinds:** `ITessage`, `ITevent`, `ITommand` and `ITuery`
- **Interfaces that declare a delivery guarantee:** `IRemotableTevent`, `IAtMostOnceTessage`, `IAtLeastOnceTessage`, `IExactlyOnceTevent`,
  `IExactlyOnceTommand`, and the `IStrictlyLocal*` interfaces
- **Interfaces that declare transaction requirements:** `IMustBeSentTransactionally`, `IMustBeHandledTransactionally` and
  `ICannotBeSentRemotelyFromWithinTransaction`
- **Base classes** that implement these interfaces, in the `TessageTypes` namespace, and `TessageId`, the id that is used for deduplication
- **Publisher wrappers:** `IPublisherTevent<TTevent>` and `PublisherTevent<TTevent>`. Every tevent is routed in such a wrapper, which identifies its
  publisher
- **Interfaces for publishing and sending:** `IUnitOfWorkTeventPublisher`, `IIndependentTeventPublisher`, `IUnitOfWorkTommandSender` and
  `IIndependentTommandSender`
- **Design rules:** `TessageTypeDesignRules` checks your tessage types in a test, so that a type that breaks a rule fails your tests and not a deployment
- **Endpoint identities:** `EndpointId` identifies an endpoint across processes and restarts. `IEndpointIdentity` makes this identity a type, so that other
  processes can refer to the endpoint
- **Navigation specifications:** `NavigationSpecification` and `NavigationSpecification<TResult>` are the typermedia navigations that an API publishes for
  its clients. `Compze.Tessaging` navigates them

## Why it is separate from Compze.Tessaging

You can declare tessages without a dependency on the engine that delivers them, which is in `Compze.Tessaging`. A tapi that several processes share needs
only this package. `Compze.Teventive` depends on it for the same reason: a taggregate can raise tevents without an endpoint.

## Installation

```shell
dotnet add package Compze.Tessaging.Abstractions
```

## Source and releases

Developed in [mlidbom/Compze.Tessaging](https://github.com/mlidbom/Compze.Tessaging), which releases it together with
Compze's other packages for tessaging and hosting, all at one version.

## License

Apache-2.0
