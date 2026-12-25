using Compze.Tessaging.Engine;

namespace Compze.Tessaging.TessageBus;

///<summary>The tommand and tevent handler registrars available inside
/// <see cref="ILocalTessagingEngineBuilder.RegisterTessageBusHandlers"/> and
/// <see cref="Endpoints.EndpointBuilder.RegisterTessageBusHandlers"/>.
/// Matching tevent handlers run in registration order across both tevent registrars.</summary>
public interface ITessageBusHandlerRegistrar
{
   IExactlyOnceTommandHandlerRegistrar ExactlyOnceTommands { get; }
   IExactlyOnceTeventHandlerRegistrar ExactlyOnceTevents { get; }
   IBestEffortTeventHandlerRegistrar BestEffortTevents { get; }

   internal void AllowMissingDependencies();
}
