using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.Endpoints.BestEffort;

///<summary>A declaration of a <see cref="BestEffortEndpoint"/>. Implemented by<br/>
/// <see cref="BestEffortEndpointDeclaration{TIdentity}"/>.</summary>
public interface IBestEffortEndpointDeclaration
{
   ///<summary>Builds the declared endpoint, without starting it.</summary>
   ///<param name="containerBuilder">Builds the endpoint's own container. Pass a new one for each endpoint.</param>
   ///<param name="environment">Configures the endpoint's transport and discovery.</param>
   ///<exception cref="InvalidOperationException">The configuration is incomplete or contradictory, such as when<br/>
   /// the container cannot supply what a handler depends on.</exception>
   BestEffortEndpoint Build(IContainerBuilder containerBuilder, IEndpointEnvironment environment);
}
