# Calling endpoints from a pure Typermedia client in a test

A specification uses the production `TypermediaClient`. It runs in its own container, and calls the endpoints that its registry lists.

```csharp
await using var client = TypermediaClient.Build(new MicrosoftContainerBuilder(), IEndpointRegistry.FromAddresses(endpoint.Address!), builder =>
{
   builder.ConfigureTransport(registrar => registrar.NamedPipeEndpointTransportClient());
   builder.DeclareRequiredTypeMappings(registrar => registrar.RequireMappedTypesFromAssemblyContaining<MyTuery>());
});
var result = await client.Navigator.GetAsync(new MyTuery());
```

For TCP, call `TcpEndpointTransportClient()`. The client runs no transport server.

A call waits up to 30 seconds for an endpoint that handles it. To have a call fail at once when no such endpoint is running, call `builder.SetHandlerAvailabilityTimeout(TimeSpan.Zero)`.
