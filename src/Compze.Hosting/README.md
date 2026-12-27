# Compze.Hosting

Hosts [Compze.Tessaging](https://www.nuget.org/packages/Compze.Tessaging) endpoints in a process, and lets endpoints discover each other.

## What's in this package?

- **`EndpointHost`** manages the lifecycles of several endpoints in one process. It builds each endpoint declaration that you register with
  `RegisterEndpoint(declaration)` in the host's environment, starts the endpoints together, and disposes them together. Each endpoint runs its
  own startup phases: listen, announce, send. A host is a convenience: you can also build, start and stop an endpoint without one.
- **`InterprocessEndpointRegistry`** lets the endpoints of the processes on one machine discover each other.
- **`EndpointRegistryServer` and `NetworkEndpointRegistry`** let endpoints on several machines discover each other.

[Endpoints](https://compze.net/docs/tessaging/endpoints.html) describes how to declare and host endpoints.

## Related packages

| Package | Description |
|---------|-------------|
| [Compze.Tessaging](https://www.nuget.org/packages/Compze.Tessaging) | The endpoint types (`ExactlyOnceEndpoint` and `BestEffortEndpoint`), the LocalTessagingEngine, and `TypermediaClient` |

## Source and releases

Developed in [mlidbom/Compze.Tessaging](https://github.com/mlidbom/Compze.Tessaging), which releases it together with
Compze's other packages for tessaging and hosting, all at one version.

## License

Apache-2.0
