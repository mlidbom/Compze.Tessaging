using Compze.DependencyInjection.Abstractions;

namespace Compze.Tessaging.Endpoints.BestEffort;

///<summary>The base class of declarations of a <see cref="BestEffortEndpoint"/>. See<br/>
/// <see cref="EndpointDeclaration{TIdentity}"/>.</summary>
public abstract class BestEffortEndpointDeclaration<TIdentity> : EndpointDeclaration<TIdentity>, IBestEffortEndpointDeclaration where TIdentity : IEndpointIdentity
{
   ///<summary>Override to configure what the other members do not cover. Called after them.</summary>
   protected virtual void Declare(BestEffortEndpointBuilder endpoint) {}

   ///<inheritdoc/>
   public BestEffortEndpoint Build(IContainerBuilder containerBuilder, IEndpointEnvironment environment)
   {
      var builder = new BestEffortEndpointBuilder(containerBuilder, Configuration);
      environment.Configure(builder);
      ConfigureSharedAspects(builder);
      Declare(builder);
      return builder.Build();
   }
}
