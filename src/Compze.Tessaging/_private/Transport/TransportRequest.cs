
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging.Endpoints._private;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Transport;

class TransportRequest
{
   internal TransportRequestKind Kind { get; }

   internal RemoteCallBudget? Budget { get; }

   internal static bool IsTypermedia(TransportRequestKind kind) =>
      kind is TransportRequestKind.TypermediaTuery or TransportRequestKind.TypermediaTommandWithResult or TransportRequestKind.TypermediaVoidTommand;

   internal TessageId TessageId { get; }

   internal string PayloadTypeIdString { get; }

   internal string PayloadTypeName { get; }

   internal string Body { get; }

   internal EndpointInstance? Publisher { get; }

   internal IClientInstancePresence? SenderPresence { get; }

   internal IReadOnlyList<ExactlyOnceTessage>? ExactlyOnceTessages { get; }

   internal TransportRequest(IReadOnlyList<ExactlyOnceTessage> exactlyOnceTessages)
      : this(TransportRequestKind.ExactlyOnceTessages, GetFirstTessage(exactlyOnceTessages).TessageId, GetFirstTessage(exactlyOnceTessages).TypeIdString, GetFirstTessage(exactlyOnceTessages).TypeName, body: "")
   {
      if(exactlyOnceTessages.Any(it => it.DeliveryStreamPosition.SenderEndpointId != exactlyOnceTessages[0].DeliveryStreamPosition.SenderEndpointId))
         throw new InvalidDataException($"An {TransportRequestKind.ExactlyOnceTessages} request can contain only tessages of one sender's delivery stream.");
      ExactlyOnceTessages = exactlyOnceTessages;
   }

   internal TransportRequest(IReadOnlyList<ExactlyOnceTessage> exactlyOnceTessages, IClientInstancePresence senderPresence)
      : this(exactlyOnceTessages) => SenderPresence = senderPresence;

   static ExactlyOnceTessage GetFirstTessage(IReadOnlyList<ExactlyOnceTessage> exactlyOnceTessages) =>
      exactlyOnceTessages.Count > 0 ? exactlyOnceTessages[0] : throw new InvalidDataException($"An {TransportRequestKind.ExactlyOnceTessages} request must contain at least one tessage.");

   internal TransportRequest(TransportRequestKind kind, TessageId tessageId, TypeId payloadType, string body, RemoteCallBudget? budget = null, EndpointInstance? publisher = null)
      : this(kind, tessageId, payloadType.CanonicalString, GetPayloadTypeDescription(payloadType.Type), body, budget, publisher) {}

   internal TransportRequest(TransportRequestKind kind, TessageId tessageId, string payloadTypeIdString, string payloadTypeName, string body, RemoteCallBudget? budget, EndpointInstance? publisher, IClientInstancePresence senderPresence)
      : this(kind, tessageId, payloadTypeIdString, payloadTypeName, body, budget, publisher) => SenderPresence = senderPresence;

   internal TransportRequest(TransportRequestKind kind, TessageId tessageId, string payloadTypeIdString, string payloadTypeName, string body, RemoteCallBudget? budget = null, EndpointInstance? publisher = null)
   {
      if(IsTypermedia(kind) != budget.HasValue) throw new InvalidDataException($"Invalid budget for {kind}.");
      if((kind == TransportRequestKind.BestEffortTevent) != (publisher != null)) throw new InvalidDataException($"Invalid publisher for {kind}.");
      Publisher = publisher;
      Budget = budget;
      Kind = kind;
      TessageId = tessageId;
      PayloadTypeIdString = payloadTypeIdString;
      PayloadTypeName = payloadTypeName;
      Body = body;
   }

   internal static string GetPayloadTypeDescription(Type payloadType) =>
      $"{payloadType.GetFullNameCompilable()} ({string.Join(", ", GetTypeAssemblies(payloadType).Distinct().Select(assembly => $"{assembly.GetName().Name} {assembly.GetName().Version}"))})";

   static IEnumerable<System.Reflection.Assembly> GetTypeAssemblies(Type type) =>
      type.HasElementType
         ? GetTypeAssemblies(type.GetElementType()!)
         : [type.Assembly, ..type.GenericTypeArguments.SelectMany(GetTypeAssemblies)];

   internal sealed class ExactlyOnceTessage
   {
      internal TessageId TessageId { get; }

      internal string TypeIdString { get; }

      internal string TypeName { get; }

      internal string Body { get; }

      internal DeliveryStreamPosition DeliveryStreamPosition { get; }

      internal ExactlyOnceTessage(TessageId tessageId, string typeIdString, string typeName, string body, DeliveryStreamPosition deliveryStreamPosition)
      {
         TessageId = tessageId;
         TypeIdString = typeIdString;
         TypeName = typeName;
         Body = body;
         DeliveryStreamPosition = deliveryStreamPosition;
      }
   }
}
