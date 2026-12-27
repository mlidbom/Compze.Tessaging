using Compze.Tessaging.Endpoints;

namespace Compze.Tests.AbstractionsOnlyTapi;

public sealed class GreeterEndpoint : IEndpointIdentity
{
   public static string Name => "Greeter";
   public static EndpointId Id { get; } = new(Guid.Parse("6b0e2d47-93a1-4c58-b7f2-0e5d81c4a936"));
}
