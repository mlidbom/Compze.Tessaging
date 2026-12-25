using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.Specifications.Typermedia;

public class When_a_pure_client_connects_to_an_address_where_nothing_responds_to_the_connection_attempt : UniversalTestBase
{
   static EndpointAddress UnresponsiveAddress => new(new Uri("compze.tcp://192.0.2.1:8080/"));
   static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
   static readonly TimeSpan Margin = TimeSpan.FromSeconds(5);

   [PCT] public async Task a_call_fails_once_the_five_second_connect_timeout_runs_out_saying_that_the_address_could_not_be_connected_to()
   {
      Xunit.Assert.SkipWhen(TestEnv.Transport == Compze.Tests.Infrastructure.Matrix.Transport.NamedPipes, "A named pipe's address is on this machine, which can't vanish from itself.");
      await using var client = MatrixTypermediaClient.Build(IEndpointRegistry.FromAddresses(UnresponsiveAddress), registrar => registrar.RequireTessagingSpecificationTypeMappings(), handlerAvailabilityTimeout: TimeSpan.Zero);
      (await InvokingAsync(() => client.Navigator.GetAsync(new GreetingTuery()).WaitAsync(ConnectTimeout + Margin))
           .Must().ThrowAsync<NoHandlerForTypermediaTypeException>())
        .Which.FailedConnections.Keys.Must().SequenceEqual([UnresponsiveAddress]);
   }
}
