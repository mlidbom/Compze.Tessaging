namespace Compze.Tests.Infrastructure.Matrix;

///<summary>One combination of the pluggable components a test run exercises: which SQL backend, DI container and transport the framework is wired with. The test matrix runs the suite once per configured combination.</summary>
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
