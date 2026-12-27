using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.Hosting.Testing._private;

sealed class TestTommandRunnerLockEnvironment : IEndpointEnvironment
{
   static DirectoryInfo TestTommandRunnerLockFolder => new(Path.Combine(Path.GetTempPath(), "Compze", "Tests", "TommandRunners"));

   readonly IEndpointEnvironment _registeredEnvironment;

   internal TestTommandRunnerLockEnvironment(IEndpointEnvironment registeredEnvironment) =>
      _registeredEnvironment = registeredEnvironment;

   public void Configure(EndpointBuilder endpointBuilder) => _registeredEnvironment.Configure(endpointBuilder);

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder)
   {
      endpointBuilder.StoreTestTommandRunnerLocksIn(TestTommandRunnerLockFolder);
      _registeredEnvironment.ConfigureDomainDatabase(endpointBuilder);
   }
}
