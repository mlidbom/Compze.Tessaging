using Compze.DependencyInjection.Microsoft;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Transport.Tcp;
using Compze.Tessaging.Typermedia.Client;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tests.AcrossMachines.Lab;

///<summary>The conversing side as a pure client (<see cref="TypermediaClient"/>) over TCP that was given the lab endpoint's<br/>
/// address: its registry lists that one address.</summary>
static class ConversingPureClient
{
   ///<summary>Holds the <see cref="Conversation"/> with the lab endpoint at <paramref name="labEndpointAddress"/>.</summary>
   public static async Task RunConversationAsync(EndpointAddress labEndpointAddress, ConversationOptions options)
   {
      await using var client = TypermediaClient.Build(new MicrosoftContainerBuilder(),
                                                      IEndpointRegistry.FromAddresses(labEndpointAddress),
                                                      builder =>
                                                      {
                                                         builder.ConfigureTransport(registrar => registrar.TcpEndpointTransportClient())
                                                                .DeclareRequiredTypeMappings(registrar => registrar.RequireMappedTypesFromAssemblyContaining<RemoteLabTuery>());
                                                      });

      await new Conversation(client.Navigator, options).RunAsync();
   }
}
