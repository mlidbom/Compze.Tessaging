using Compze.Internals.Contracts;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Underscore;

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public abstract class RestartedHostSpecification : UniversalTestBase
{
   TestingEndpointHost? _host;

   protected IDependencyInjectionContainer RootContainer { get; } = TestEnv.DIContainer.CreateTestingContainerBuilder()
                                                                           ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded())
                                                                           .Build();

   protected TestingEndpointHost Host => _host._assert().NotNull();

   protected async Task<TestingEndpointHost> BuildNextHostAsync(IDependencyInjectionContainer? rootContainer = null)
   {
      await StopHostAsync();
      return _host = MatrixEndpointHost.Create(rootContainer ?? RootContainer);
   }

   protected async Task StopHostAsync()
   {
      if(_host is not {} host) return;
      _host = null;
      await host.DisposeWithoutAwaitingTessagesInFlightAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      try
      {
         await StopHostAsync();
      }
      finally
      {
         await RootContainer.DisposeAsync();
      }
   }
}
