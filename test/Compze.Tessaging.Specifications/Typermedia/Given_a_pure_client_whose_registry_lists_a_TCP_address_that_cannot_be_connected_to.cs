using System.Net.Sockets;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia;

public class Given_a_pure_client_whose_registry_lists_a_TCP_address_that_cannot_be_connected_to : UniversalTestBase
{
   [PCT] public Task because_its_host_name_cannot_be_resolved_a_call_fails_with_an_IOException_that_names_the_address_and_the_reason() =>
      AssertCallFailsWithAnIOExceptionThatNamesTheAddressAndTheReasonAsync("compze.tcp://no-such-host.invalid:8080/");

   [PCT] public Task because_it_is_a_multicast_address_a_call_fails_with_an_IOException_that_names_the_address_and_the_reason() =>
      AssertCallFailsWithAnIOExceptionThatNamesTheAddressAndTheReasonAsync("compze.tcp://224.0.0.1:8080/");

   static async Task AssertCallFailsWithAnIOExceptionThatNamesTheAddressAndTheReasonAsync(string uri)
   {
      Xunit.Assert.SkipWhen(TestEnv.Transport == Compze.Tests.Infrastructure.Matrix.Transport.NamedPipes, "A named pipe's address has neither a host name to resolve nor a network to reach it over.");
      var address = new EndpointAddress(new Uri(uri));
      await using var client = MatrixTypermediaClient.Build(IEndpointRegistry.FromAddresses(address), registrar => registrar.RequireTessagingSpecificationTypeMappings(), handlerAvailabilityTimeout: TimeSpan.Zero);
      var failedConnections = (await InvokingAsync(() => client.Navigator.GetAsync(new GreetingTuery())).Must().ThrowAsync<NoHandlerForTypermediaTypeException>()).Which.FailedConnections;

      failedConnections.Keys.Must().SequenceEqual([address]);
      var failure = failedConnections[address].Must().BeAssignableTo<IOException>().Actual;
      var reason = failure.InnerException.Must().BeAssignableTo<SocketException>().Actual;
      failure.Message.Must().Contain(address.Uri.ToString()).Contain(reason.Message);
   }
}
