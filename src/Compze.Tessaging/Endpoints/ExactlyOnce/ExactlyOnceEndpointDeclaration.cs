using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus.AtLeastOnce;

namespace Compze.Tessaging.Endpoints.ExactlyOnce;

///<summary>The base class of declarations of an <see cref="ExactlyOnceEndpoint"/>. See<br/>
/// <see cref="EndpointDeclaration{TIdentity}"/>.</summary>
public abstract class ExactlyOnceEndpointDeclaration<TIdentity> : EndpointDeclaration<TIdentity>, IExactlyOnceEndpointDeclaration where TIdentity : IEndpointIdentity
{
   ///<summary>How long the endpoint retries a tessage whose handling fails, before it marks the tessage failed.<br/>
   /// Null, the default, means 5 minutes.</summary>
   protected virtual RetryPolicy? RetryPolicy => null;

   ///<summary>Override to register handlers of exactly-once tommands.</summary>
   protected virtual void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) {}

   ///<summary>Override to register deferred tommand handlers, which run in their own unit of work after the<br/>
   /// sender's has committed. See <see cref="IDeferredTommandHandlerRegistrar"/>.</summary>
   protected virtual void RegisterDeferredTommandHandlers(IDeferredTommandHandlerRegistrar handle) {}

   ///<summary>Override to register handlers of exactly-once tevents.</summary>
   protected virtual void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) {}

   ///<summary>Override to register tommand handlers that run outside any transaction. See<br/>
   /// <see cref="ExactlyOnceEndpointBuilder.RegisterNonTransactionalAtLeastOnceTommandHandlers"/>.</summary>
   protected virtual void RegisterNonTransactionalAtLeastOnceTommandHandlers(INonTransactionalAtLeastOnceTommandHandlerRegistrar registrar) {}

   ///<summary>Override to configure what the other members do not cover, such as a tevent store. Called after<br/>
   /// them.</summary>
   protected virtual void Declare(ExactlyOnceEndpointBuilder endpoint) {}

   ///<inheritdoc/>
   public ExactlyOnceEndpoint Build(IContainerBuilder containerBuilder, IEndpointEnvironment environment)
   {
      var builder = new ExactlyOnceEndpointBuilder(containerBuilder, Configuration);
      environment.Configure(builder);
      environment.ConfigureDomainDatabase(builder);
      ConfigureSharedAspects(builder);
      if(RetryPolicy is {} retryPolicy) builder.UseRetryPolicy(retryPolicy);
      builder.RegisterTessageBusHandlers(handle =>
      {
         RegisterExactlyOnceTommandHandlers(handle.ExactlyOnceTommands);
         RegisterExactlyOnceTeventHandlers(handle.ExactlyOnceTevents);
      });
      builder.RegisterDeferredTessageBusHandlers(RegisterDeferredTommandHandlers);
      builder.RegisterNonTransactionalAtLeastOnceTommandHandlers(RegisterNonTransactionalAtLeastOnceTommandHandlers);
      Declare(builder);
      return builder.Build();
   }
}
