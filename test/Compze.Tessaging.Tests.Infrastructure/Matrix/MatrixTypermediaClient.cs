using Compze.Tests.Infrastructure.Matrix;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia.Client;
using Compze.Internals.Testing;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public static class MatrixTypermediaClient
{
   public static TypermediaClient Build(EndpointAddress endpointAddress, Action<IComponentRegistrar> declareRequiredTypeMappings) =>
      Build(IEndpointRegistry.FromAddresses(endpointAddress), declareRequiredTypeMappings);

   public static TypermediaClient Build(IEndpointRegistry registry, Action<IComponentRegistrar> declareRequiredTypeMappings, TimeSpan? handlerAvailabilityTimeout = null)
   {
      var transport = TestEnv.Transport;
      var containerBuilder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      return TypermediaClient.Build(containerBuilder, registry, client =>
      {
         client.ConfigureTransport(registrar => transport.RegisterClientTransport(registrar)).DeclareRequiredTypeMappings(declareRequiredTypeMappings);
         if(handlerAvailabilityTimeout is {} timeout) client.SetHandlerAvailabilityTimeout(timeout);
      });
   }
}
