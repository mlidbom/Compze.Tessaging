namespace Compze.Tests.Infrastructure.Matrix;

public sealed class PluggableComponents
{
   public PluggableComponents(SqlLayer sqlLayer, DIContainer diContainer, Transport transport)
   {
      SqlLayer = sqlLayer;
      DiContainer = diContainer;
      Transport = transport;
   }

   public SqlLayer SqlLayer { get; }
   public DIContainer DiContainer { get; }
   public Transport Transport { get; }

   public override string ToString() => $"{SqlLayer}:{DiContainer}:{Transport}";
}
