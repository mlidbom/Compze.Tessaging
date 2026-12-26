using System.Runtime.CompilerServices;

namespace Compze.Tessaging.IntegrationSpecifications;

public static class IntegrationSpecificationsModuleInitializer
{
   [ModuleInitializer]
   public static void Initialize()
   {
      //Forces the Compze.Tests.Infrastructure assembly to load, so that its module initializers run.
      // ReSharper disable once UnusedVariable
      var ignored = typeof(Compze.Tests.Infrastructure.TestFixtureHelper);
   }
}
