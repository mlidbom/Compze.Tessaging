using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Transport;

class ReceivedTessageTypes
{
   internal static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(Singleton.For<ReceivedTessageTypes>()
                                  .CreatedBy((ITypeMap typeMap, FatalFailures fatalFailures, EndpointConfiguration configuration) => new ReceivedTessageTypes(typeMap, fatalFailures, configuration)));

   readonly ITypeMap _typeMap;
   readonly FatalFailures _fatalFailures;
   readonly EndpointConfiguration _configuration;

   ReceivedTessageTypes(ITypeMap typeMap, FatalFailures fatalFailures, EndpointConfiguration configuration)
   {
      _typeMap = typeMap;
      _fatalFailures = fatalFailures;
      _configuration = configuration;
   }

   internal void AssertTessageTypeMapped(TransportRequest.ExactlyOnceTessage tessage) =>
      AssertTypeMapped(tessage.TypeIdString, tessage.TypeName, "an exactly-once tessage",
                             upgradeGuidance: "Upgrade this endpoint to that version of the tapi and start it again: the tevent waits in the publisher's outbox until then.");

   internal void AssertTessageTypeMapped(TransportRequest request)
   {
      Argument.Assert(request.Kind == TransportRequestKind.BestEffortTevent);
      AssertTypeMapped(request.PayloadTypeIdString, request.PayloadTypeName, "a best-effort tevent",
                             upgradeGuidance: "Upgrade this endpoint to that version of the tapi and start it again. Best-effort tevents published to it meanwhile, this one included, may be lost, as best-effort delivery allows.");
   }

   void AssertTypeMapped(string typeIdString, string typeName, string tessageKind, string upgradeGuidance)
   {
      if(_typeMap.TryGetId(typeIdString, out _)) return;

      var failure = new InvalidOperationException(GetUnmappedTypeMessage(typeIdString, typeName, tessageKind, upgradeGuidance));
      _fatalFailures.Report(failure);
      throw failure;
   }

   string GetUnmappedTypeMessage(string typeIdString, string typeName, string tessageKind, string upgradeGuidance) =>
      $"The endpoint {_configuration.Name} received {tessageKind} of the type {typeName}, type id {typeIdString}, which it has no type mapping for, so it stops. "
    + "A tessage arrives only where this endpoint's advertisement routes it, which lists only types this endpoint maps, so it is a tevent whose type is new in a newer version of its tapi, the assembly that declares it, than this endpoint runs, matching one of this endpoint's subscriptions through a supertype. "
    + "Only the endpoint that serves a tapi, the one that publishes its tevents, may run a newer version of it, and the endpoints subscribing through a supertype must be upgraded before it publishes a new tevent type. "
    + upgradeGuidance;
}
