using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.Threading;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.SameMachine;
using Compze.Tests.SameMachine.EndpointHostProcess;
using Compze.Threading.Testing;
using Compze.TypeIdentifiers.DependencyInjection;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.WithEveryThreadPoolThreadHeld;

///<summary>The navigator of a pure client (<see cref="TypermediaClient"/>) calling an endpoint that a process of its own hosts, which it finds through the shared registry<br/>
/// that the endpoint announced itself in. The client is built and makes its first synchronous call while the thread pool of this process is exhausted<br/>
/// (<see cref="ExhaustedThreadPool"/>). So finding the endpoint, opening the first connection to it and receiving the response all go without the pool. The endpoint<br/>
/// host process serves the call on its own pool.</summary>
[Collection(nameof(SpecificationsHoldingEveryThreadPoolThread))]
public class The_navigator_of_a_typermedia_client_calling_another_process : Given_a_separate_process_hosting_a_typermedia_endpoint_discovered_through_a_shared_interprocess_registry
{
   TypermediaClient? _client;

   protected override async Task DisposeAsyncInternal()
   {
      if(_client != null) await _client.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   ResponderIdentity GetWithExhaustedThreadPool(IEndpointRegistry registry) => ExhaustedThreadPool.RunWithTimeoutDump(() =>
   {
      _client = MatrixTypermediaClient.Build(registry, registrar => registrar.RequireMappedTypesFromAssemblyContaining<HostEndpointIdentityTuery>());
      return _client.Navigator.Get(new HostEndpointIdentityTuery());
   });

   [PCT] public void its_first_synchronous_Get_finds_the_endpoint_in_the_registry_and_receives_its_response() =>
      GetWithExhaustedThreadPool(Registry).AnsweredBy.Must().Be(EndpointHostProcessEndpointIdentity.Name);

   [PCT] public void its_first_synchronous_Get_of_an_endpoint_at_a_TCP_address_with_a_host_name_receives_its_response()
   {
      Assert.SkipUnless(TestEnv.Transport == MatrixTransport.Tcp, "This specification connects to a TCP endpoint by host name.");
      var endpointHostAddress = new EndpointAddress(new UriBuilder(AwaitHostProcessAddress().Uri) { Host = "localhost" }.Uri);
      GetWithExhaustedThreadPool(IEndpointRegistry.FromAddresses(endpointHostAddress)).AnsweredBy.Must().Be(EndpointHostProcessEndpointIdentity.Name);
   }
}
