# Calling endpoints from a pure Typermedia client in a test

A test uses the same `TypermediaClient` as production code. The client has its own container, and calls the endpoints that its registry lists.

```csharp
await using var client = TypermediaClient.Build(new MicrosoftContainerBuilder(), IEndpointRegistry.FromAddresses(endpoint.Address!), builder =>
{
   builder.ConfigureTransport(registrar => registrar.NamedPipeEndpointTransportClient());
   builder.DeclareRequiredTypeMappings(registrar => registrar.RequireMappedTypesFromAssemblyContaining<MyTuery>());
});
var result = await client.Navigator.GetAsync(new MyTuery());
```

For TCP, call `TcpEndpointTransportClient()` instead. The client runs no transport server.

A call waits up to 30 seconds for an endpoint that handles it. To make calls fail immediately when no such endpoint is running, call `builder.SetHandlerAvailabilityTimeout(TimeSpan.Zero)`.
