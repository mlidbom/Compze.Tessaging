using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging.Endpoints;

///<summary>The base class of <see cref="ExactlyOnceEndpointDeclaration{TIdentity}"/> and<br/>
/// <see cref="BestEffortEndpointDeclaration{TIdentity}"/>. A declaration defines an endpoint: its identity, its<br/>
/// handlers, and how it treats other endpoints. Override the members that the endpoint needs.</summary>
///<remarks>What differs between deployments, such as the transport and the database, is in the<br/>
/// <see cref="IEndpointEnvironment"/>. A declaration can be built any number of times, so production and tests can<br/>
/// run the same endpoint.</remarks>
///<typeparam name="TIdentity">The type that defines the endpoint's name and id. Usually the declaration itself.<br/>
/// Use a separate type if processes that do not have the declaration refer to the endpoint.</typeparam>
public abstract class EndpointDeclaration<TIdentity> where TIdentity : IEndpointIdentity
{
   private protected EndpointConfiguration Configuration { get; }

   ///<summary>Creates a declaration of the endpoint whose name and id <typeparamref name="TIdentity"/> defines.</summary>
   protected EndpointDeclaration() => Configuration = new EndpointConfiguration(TIdentity.Name, TIdentity.Id);

   ///<summary>The endpoints for which tevents are held until this endpoint has discovered them. See<br/>
   /// <see cref="EndpointBuilder.RequirePeers"/>. Empty by default.</summary>
   protected virtual IReadOnlyList<EndpointId> RequiredPeers => [];

   ///<summary>The endpoints for which best-effort tevents are not queued while they are disconnected. See<br/>
   /// <see cref="EndpointBuilder.DoNotQueueTeventsFor"/>. Empty by default.</summary>
   protected virtual IReadOnlyList<EndpointId> UnqueuedPeers => [];

   ///<summary>How long a send waits for a handler that cannot be reached. See<br/>
   /// <see cref="EndpointBuilder.SetHandlerAvailabilityTimeout"/>. Null, the default, means 30 seconds.</summary>
   protected virtual TimeSpan? HandlerAvailabilityTimeout => null;

   ///<summary>Override to register components in the endpoint's container, and the type mappings the endpoint<br/>
   /// needs, with <c>registrar.RequireMappedTypesFromAssemblyContaining&lt;T&gt;()</c>.</summary>
   protected virtual void RegisterComponents(IComponentRegistrar registrar) {}

   ///<summary>Override to register handlers of tevents that are not exactly-once.</summary>
   protected virtual void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) {}

   ///<summary>Override to register handlers of typermedia tommands that run in a unit of work.</summary>
   protected virtual void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) {}

   ///<summary>Override to register handlers of <see cref="TessageTypes.INonTransactionalTypermediaTommand"/>s,<br/>
   /// which run outside any transaction.</summary>
   protected virtual void RegisterNonTransactionalTypermediaTommandHandlers(INonTransactionalTypermediaTommandHandlerRegistrar handle) {}

   ///<summary>Override to register tuery handlers.</summary>
   protected virtual void RegisterTueryHandlers(ITueryHandlerRegistrar handle) {}

   ///<summary>Override to register observers of committed tevents, which run outside any transaction. See<br/>
   /// <see cref="ITeventObservationRegistrar"/>.</summary>
   protected virtual void ObserveTevents(ITeventObservationRegistrar observe) {}

   ///<summary>Override to register observers of the tevents that the endpoint publishes about itself, such as a<br/>
   /// failed handling attempt. See <see cref="IAdministrationTeventObservationRegistrar"/>.</summary>
   protected virtual void ObserveAdministrationTevents(IAdministrationTeventObservationRegistrar observe) {}

   private protected void ConfigureSharedAspects(EndpointBuilder builder)
   {
      if(HandlerAvailabilityTimeout is {} timeout) builder.SetHandlerAvailabilityTimeout(timeout);

      builder.RequirePeers([.. RequiredPeers])
             .DoNotQueueTeventsFor([.. UnqueuedPeers])
             .RegisterComponents(RegisterComponents)
             .RegisterTessageBusHandlers(handle => RegisterBestEffortTeventHandlers(handle.BestEffortTevents))
             .RegisterTypermediaHandlers(handle =>
              {
                 RegisterTypermediaTommandHandlers(handle.Tommands);
                 RegisterNonTransactionalTypermediaTommandHandlers(handle.NonTransactionalTommands);
                 RegisterTueryHandlers(handle.Tueries);
              })
             .ObserveTevents(ObserveTevents)
             .ObserveAdministrationTevents(ObserveAdministrationTevents);
   }
}
