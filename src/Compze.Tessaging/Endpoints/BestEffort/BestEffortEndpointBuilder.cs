using Compze.Internals.Contracts;
using Compze.TypeIdentifiers;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Administration._private;
using Compze.Tessaging.Engine.HandlerRegistration;

namespace Compze.Tessaging.Endpoints.BestEffort;

///<summary>Configures a <see cref="BestEffortEndpoint"/> while it is being built. See<br/>
/// <see cref="EndpointBuilder"/>.</summary>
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
                   $"The best-effort endpoint '{Configuration.Name}' declares {string.Join(", ", conflictingPeerIds)} both as a peer that it requires ({nameof(RequirePeers)}) and as a peer for which it queues no tevents ({nameof(DoNotQueueTeventsFor)}). It publishes only best-effort tevents, so nothing would be held for the peer. Declare the peer in only one of the two. If exactly-once tevents must be held for the peer, declare an exactly-once endpoint, which can declare a peer in both.");
   }

   private protected override void RegisterTierComponents() => NoInboxAdministration.RegisterWith(Registrar);

   private protected override ISet<TypeId> ValidateHandlerMapAndGetAdvertisedTypeIds(TessageHandlerMap handlerMap)
   {
      var exactlyOnceTessageTypes = handlerMap.GetRegisteredTypesRequiringExactlyOnceDelivery();
      State.Assert(exactlyOnceTessageTypes.Count == 0,
                   $"A best-effort endpoint cannot handle or observe tessage types that require exactly-once delivery, because it has no inbox in which to store, deduplicate and retry them. Handlers or observers are registered for these types: {string.Join(", ", exactlyOnceTessageTypes.Select(it => it.FullName))}. Declare an exactly-once endpoint instead, or handle only tessage types that do not require exactly-once delivery.");

      return base.ValidateHandlerMapAndGetAdvertisedTypeIds(handlerMap);
   }
}
