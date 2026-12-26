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
                             upgradeGuidance: "Upgrade this endpoint to that version of the tapi, and start it again. Until then, the tevent waits in the publisher's outbox.");

   internal void AssertTessageTypeMapped(TransportRequest request)
   {
      Argument.Assert(request.Kind == TransportRequestKind.BestEffortTevent);
      AssertTypeMapped(request.PayloadTypeIdString, request.PayloadTypeName, "a best-effort tevent",
                             upgradeGuidance: "Upgrade this endpoint to that version of the tapi, and start it again. Best-effort tevents that are published to it until then, including this one, can be lost.");
   }

   void AssertTypeMapped(string typeIdString, string typeName, string tessageKind, string upgradeGuidance)
   {
      if(_typeMap.TryGetId(typeIdString, out _)) return;

      var failure = new InvalidOperationException(GetUnmappedTypeMessage(typeIdString, typeName, tessageKind, upgradeGuidance));
      _fatalFailures.Report(failure);
      throw failure;
   }

   string GetUnmappedTypeMessage(string typeIdString, string typeName, string tessageKind, string upgradeGuidance) =>
      $"The endpoint {_configuration.Name} stops, because it received {tessageKind} of the type {typeName}, type id {typeIdString}, for which it has no type mapping. "
    + "The tessage is a tevent that matches one of this endpoint's subscriptions through a supertype. Its publisher runs a newer version of the tevent's tapi, the assembly that declares the type, than this endpoint does. "
    + "The endpoints that subscribe through a supertype must be upgraded before the publisher publishes a new tevent type. "
    + upgradeGuidance;
}
