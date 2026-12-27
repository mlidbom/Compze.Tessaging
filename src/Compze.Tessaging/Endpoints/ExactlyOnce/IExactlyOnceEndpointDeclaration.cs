using Compze.DependencyInjection.Abstractions;

namespace Compze.Tessaging.Endpoints.ExactlyOnce;

///<summary>A declaration of an <see cref="ExactlyOnceEndpoint"/>. Implemented by<br/>
/// <see cref="ExactlyOnceEndpointDeclaration{TIdentity}"/>.</summary>
public interface IExactlyOnceEndpointDeclaration
{
   ///<summary>Builds the declared endpoint, without starting it.</summary>
   ///<param name="containerBuilder">Builds the endpoint's own container. Pass a new one for each endpoint.</param>
   ///<param name="environment">Configures the endpoint's transport, discovery and domain database.</param>
   ///<exception cref="InvalidOperationException">The configuration is incomplete or contradictory, such as when<br/>
   /// the container cannot supply what a handler depends on.</exception>
   ExactlyOnceEndpoint Build(IContainerBuilder containerBuilder, IEndpointEnvironment environment);
}
