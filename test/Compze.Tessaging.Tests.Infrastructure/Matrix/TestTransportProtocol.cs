namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public static class TestTransportProtocol
{
   public const byte Version = 9;

   public static string CreateUniquePipeName() => $"Compze.v{Version}.{Guid.NewGuid():N}";
}
