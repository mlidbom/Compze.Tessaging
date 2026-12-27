using Compze.DependencyInjection.Microsoft;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Transport.Tcp;
using Compze.Tessaging.Typermedia.Client;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tests.AcrossMachines.Lab;

static class ConversingPureClient
{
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
