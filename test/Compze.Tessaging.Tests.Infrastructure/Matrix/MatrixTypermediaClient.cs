using Compze.Tests.Infrastructure.Matrix;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia.Client;
using Compze.Internals.Testing;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

///<summary>A pure client in its own container using the active matrix case's client transport.</summary>
public static class MatrixTypermediaClient
{
   ///<summary>A client of the endpoint at <paramref name="endpointAddress"/>.</summary>
   public static TypermediaClient Build(EndpointAddress endpointAddress, Action<IComponentRegistrar> declareRequiredTypeMappings) =>
      Build(IEndpointRegistry.FromAddresses(endpointAddress), declareRequiredTypeMappings);

   ///<summary>A client of the endpoints that <paramref name="registry"/> lists.</summary>
   ///<param name="registry">Lists the endpoints.</param>
   ///<param name="declareRequiredTypeMappings">The type mappings that the client's tessages need.</param>
   ///<param name="handlerAvailabilityTimeout">How long a call waits for its endpoint. Null means the client's default.</param>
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
