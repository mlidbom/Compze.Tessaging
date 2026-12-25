using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia;

public class Given_an_applications_registry_that_throws_when_its_wait_is_cancelled : UniversalTestBase
{
   static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(30);

   ServerInstance _server = null!;

   protected override async Task InitializeAsyncInternal() => _server = await ServerInstance.StartAsync();
   protected override async Task DisposeAsyncInternal() => await _server.DisposeAsync();

   sealed class ApplicationRegistry(EndpointAddress address, Func<CancellationToken, Exception> createException) : IEndpointRegistry
   {
      readonly EndpointAddress _address = address;
      readonly Func<CancellationToken, Exception> _createException = createException;

      public IEnumerable<EndpointAddress> ServerEndpointAddresses => [_address];

      public void AwaitPossibleMembershipChange(TimeSpan timeout, CancellationToken cancellationToken)
      {
         if(cancellationToken.WaitHandle.WaitOne(timeout)) throw _createException(cancellationToken);
      }
   }

   ApplicationRegistry RegistryThrowingOperationCanceledException => new(_server.Endpoint.Address!, token => new OperationCanceledException(token));
   ApplicationRegistry RegistryThrowingIOException => new(_server.Endpoint.Address!, _ => new IOException("The connection to the registry's server was lost."));

   static async Task<int> CallThroughClientAsync(IEndpointRegistry registry)
   {
      await using var client = MatrixTypermediaClient.Build(registry, registrar => registrar.RequireTessagingSpecificationTypeMappings());
      return (await client.Navigator.GetAsync(new NumberTuery()).WaitAsync(CallTimeout)).Value;
   }

   [PCT] public async Task a_pure_client_finds_the_endpoint() =>
      (await CallThroughClientAsync(RegistryThrowingOperationCanceledException)).Must().Be(1);

   [PCT] public async Task a_pure_client_finds_the_endpoint_also_when_the_registry_fails_at_that_moment() =>
      (await CallThroughClientAsync(RegistryThrowingIOException)).Must().Be(1);

   [PCT] public async Task an_endpoint_starts_and_finds_the_endpoint()
   {
      await using var caller = new CallerDeclaration(TimeProvider.System).Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment(RegistryThrowingOperationCanceledException));
      await caller.StartAsync();
      (await caller.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new NumberTuery()).WaitAsync(CallTimeout)).Value.Must().Be(1);
   }
}
