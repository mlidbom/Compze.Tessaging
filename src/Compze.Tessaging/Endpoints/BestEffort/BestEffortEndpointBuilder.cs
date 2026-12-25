using Compze.Internals.Contracts;
using Compze.TypeIdentifiers;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Administration._private;
using Compze.Tessaging.Engine.HandlerRegistration;

namespace Compze.Tessaging.Endpoints.BestEffort;

///<summary>The <see cref="EndpointBuilder"/> a <see cref="BestEffortEndpoint"/> is built through.<br/>
/// The best-effort tier declares no database: it persists nothing, which is exactly what makes it the tier with zero<br/>
/// operational ceremony.</summary>
public sealed class BestEffortEndpointBuilder : EndpointBuilder
{
   internal BestEffortEndpointBuilder(IContainerBuilder containerBuilder, EndpointConfiguration configuration) : base(containerBuilder, configuration) {}

   internal BestEffortEndpoint Build() =>
      BuildEndpoint(container => new BestEffortEndpoint(container, Configuration, AddressAnnouncers, EndpointRegistry));

   private protected override void AssertConfigurationComplete()
   {
      base.AssertConfigurationComplete();
      var conflictingPeerIds = RequiredPeerIds.Intersect(UnqueuedPeerIds).ToList();
      State.Assert(conflictingPeerIds.Count == 0,
                   $"The best-effort endpoint '{Configuration.Name}' declares {string.Join(", ", conflictingPeerIds)} both as a peer it requires ({nameof(RequirePeers)}) and as one it queues no tevents for ({nameof(DoNotQueueTeventsFor)}). All it publishes is best-effort, so nothing would be held for the peer. Declare the peer in one of the two. If tevents must be held for it, declare an exactly-once endpoint, which holds its exactly-once tevents for a peer in both.");
   }

   private protected override void RegisterTierComponents() => NoInboxAdministration.RegisterWith(Registrar);

   private protected override ISet<TypeId> ValidateHandlerMapAndGetAdvertisedTypeIds(TessageHandlerMap handlerMap)
   {
      var exactlyOnceTessageTypes = handlerMap.GetRegisteredTypesRequiringExactlyOnceDelivery();
      State.Assert(exactlyOnceTessageTypes.Count == 0,
                   $"This best-effort endpoint wires no exactly-once delivery machinery — no inbox to persist, dedup, and retry with — but handlers are registered for tessage types whose declared contract demands it: {string.Join(", ", exactlyOnceTessageTypes.Select(it => it.FullName))}. A subscription takes the tessage type's full declared guarantee (observation included: observing a remote exactly-once tevent still requires receiving it exactly-once), and an endpoint that cannot honor a guarantee must not advertise for it. Declare an exactly-once endpoint instead, or handle tessage types that declare no exactly-once contract.");

      return base.ValidateHandlerMapAndGetAdvertisedTypeIds(handlerMap);
   }
}
