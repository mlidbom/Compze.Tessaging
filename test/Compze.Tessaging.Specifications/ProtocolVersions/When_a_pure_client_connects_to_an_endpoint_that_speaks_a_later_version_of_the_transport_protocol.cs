using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;
using static Compze.Must.MustActions;

// ReSharper disable InconsistentNaming for testing
#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ProtocolVersions;

///<summary>A pure client (<see cref="TypermediaClient"/>), which speaks the transport protocol's current version, finds in its registry<br/>
/// an endpoint that speaks the next: a version that no Compze speaks yet, so the endpoint is simulated<br/>
/// (<see cref="SimulatedNextVersionEndpoint"/>).</summary>
///<remarks>It is what happens when the two were deployed with Compze packages of different versions. No exchange between<br/>
/// them can work, so a call that waits for no endpoint is to fail as soon as the client detects the mismatch, and to say what to do about it: in its message, to<br/>
/// whoever deploys the two, and in <see cref="NoHandlerForTypermediaTypeException.FailedConnections"/>, to code that launches the endpoint and can replace it.</remarks>
///<remarks>The registry's clock stands still, so the client tries to connect only once.</remarks>
public class When_a_pure_client_connects_to_an_endpoint_that_speaks_a_later_version_of_the_transport_protocol : UniversalTestBase
{
   static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(15);

   readonly TemporaryEndpointRegistry _registry = new(new FakeTimeProvider());
   TypermediaClient _client = null!;
   SimulatedNextVersionEndpoint _endpoint = null!;
   NoHandlerForTypermediaTypeException _failure = null!;

   protected override async Task InitializeAsyncInternal()
   {
      _endpoint = SimulatedNextVersionEndpoint.CreateForMatrixTransport();
      _registry.Registry.AnnounceEndpointAddress(EndpointId.New(), _endpoint.Address);
      _client = MatrixTypermediaClient.Build(_registry.Registry, registrar => registrar.RequireTessagingSpecificationTypeMappings(), handlerAvailabilityTimeout: TimeSpan.Zero);
      _failure = (await InvokingAsync(() => _client.Navigator.GetAsync(new GreetingTuery()).WaitAsync(CallTimeout))
                         .Must().ThrowAsync<NoHandlerForTypermediaTypeException>()).Which;
   }

   ProtocolVersionMismatchException ProtocolMismatch => _failure.FailedConnections[_endpoint.Address].Must().BeAssignableTo<ProtocolVersionMismatchException>().Actual;

   protected override async Task DisposeAsyncInternal()
   {
      await _client.DisposeAsync();
      await _endpoint.DisposeAsync();
      _registry.Dispose();
   }

   [PCT] public void a_call_fails_saying_where_the_endpoint_listens_and_which_version_each_of_the_two_speaks() =>
      _failure.Message.Must().Contain($"{_endpoint.Address.Uri}: The endpoint speaks version {SimulatedNextVersionEndpoint.ProtocolVersion} of Compze's transport protocol and this process speaks version {TestTransportProtocol.Version}");

   [PCT] public void the_failure_says_to_upgrade_the_clients_process_which_speaks_the_older_version() =>
      _failure.Message.Must().Contain("Upgrade the Compze packages of this process, which speaks the older version.");

   [PCT] public void the_failed_connections_reason_is_a_ProtocolVersionMismatchException_that_says_the_clients_process_speaks_the_current_version() =>
      ProtocolMismatch.LocalProtocolVersion.Must().Be((int)TestTransportProtocol.Version);

   [PCT] public void the_failed_connections_reason_is_a_ProtocolVersionMismatchException_that_says_the_endpoint_speaks_the_later_version() =>
      ProtocolMismatch.EndpointProtocolVersion.Must().Be((int)SimulatedNextVersionEndpoint.ProtocolVersion);

   [PCT] public void the_client_connected_to_the_endpoint_no_more_than_once() => _endpoint.ConnectionCount.Must().BeLessThanOrEqualTo(1);

   [PCT] public void over_named_pipes_the_client_never_connected_to_the_endpoint_whose_pipe_name_says_its_version()
   {
      Xunit.Assert.SkipUnless(TestEnv.Transport == Compze.Tests.Infrastructure.Matrix.Transport.NamedPipes, "Only the address of a named pipe says which version its endpoint speaks.");
      _endpoint.ConnectionCount.Must().Be(0);
   }
}
