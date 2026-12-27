using System.Diagnostics.CodeAnalysis;
using Compze.Internals.Contracts;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.Transport;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Transport;

static class TransportTessage
{
   public class Incoming
   {
      internal readonly TessageId TessageId;
      readonly TessagingSerializer _serializer;
      internal readonly string Body;
      internal readonly TypeId TessageTypeId;
      readonly Type _tessageType;
      readonly ITypeMap _typeMap;
      IExactlyOnceTevent? _wrappedTevent;
      internal readonly TransportTessageType TessageTypeEnum;

      internal readonly DeliveryStreamPosition? DeliveryStreamPosition;

      ITessage? _tessage;

      internal ITessage? DeserializedApplicationTessage => _wrappedTevent ?? _tessage;

      ///<summary>Null also if the tessage has not been deserialized yet.</summary>
      internal TypeId? WrappedTeventTypeId => _wrappedTevent is {} tevent && _typeMap.TryGetId(tevent.GetType(), out var id) ? id : null;

      internal ITessage GetOrDeserializeTessage()
      {
         if(_tessage == null)
         {
            var deserialized = DeserializeTessage();
            if(deserialized is IPublisherTevent<IExactlyOnceTevent> wrapper) _wrappedTevent = wrapper.Tevent;
            _tessage = deserialized;
         }

         return _tessage;
      }

      internal Exception? DeserializeAndCacheOrReturnFailure() => RunAndCaptureFailure(() => GetOrDeserializeTessage());

      internal bool TryReadApplicationTessageWithoutCaching([NotNullWhen(true)] out ITessage? applicationTessage)
      {
         var read = DeserializedApplicationTessage;
         if(read == null && RunAndCaptureFailure(() => read = GetApplicationTessage(DeserializeTessage())) != null) read = null;
         applicationTessage = read;
         return read != null;
      }

      static ITessage GetApplicationTessage(ITessage deserialized) => deserialized is IPublisherTevent<IExactlyOnceTevent> wrapper ? wrapper.Tevent : deserialized;

      static Exception? RunAndCaptureFailure(Action deserialize)
      {
         try
         {
            deserialize();
            return null;
         }
#pragma warning disable CA1031 //Deserializing the body can throw anything. The inbox then marks the tessage failed with the exception: see HandlerExecutionTask.MarkFailedOnFirstHandlingAttemptAsync.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            return failure;
         }
      }

      ITessage DeserializeTessage()
      {
         var deserialized = TessageTypeEnum is TransportTessageType.ExactlyOnceTevent or TransportTessageType.BestEffortTevent
                               ? _serializer.DeserializeReceivedTevent(_tessageType, Body)
                               : _serializer.DeserializeTessage(_tessageType, Body);

         if(deserialized is IPublisherTevent<IExactlyOnceTevent> wrapper) State.Assert(TessageId == wrapper.Tevent.Id);
         else if(deserialized is ITessageWithIdentity identified) State.Assert(TessageId == identified.Id);
         return deserialized;
      }

      internal Incoming(string body, string persistedTypeString, TessageId tessageId, ITypeMap typeMap, TessagingSerializer serializer, DeliveryStreamPosition? deliveryStreamPosition = null)
      {
         _serializer = serializer;
         _typeMap = typeMap;
         Body = body;
         TessageTypeId = typeMap.GetId(persistedTypeString);
         _tessageType = TessageTypeId.Type;
         TessageTypeEnum = _tessageType.TransportTessageType();
         TessageId = tessageId;
         DeliveryStreamPosition = deliveryStreamPosition;
      }
   }

   public class Outgoing
   {
      internal readonly TessageId TessageId;

      internal readonly TypeId Type;
      internal readonly string Body;
      internal readonly TransportTessageType TessageTypeEnum;

      internal readonly long? DeliveryStreamSequenceNumber;

      internal static Outgoing Create(ITessage tessage, TessageId dedupId, ITypeMap typeMap, TessagingSerializer serializer)
      {
         var body = serializer.SerializeTessage(tessage);
         return new Outgoing(typeMap.GetId(tessage.GetType()), body, dedupId);
      }

      internal Outgoing(TypeId typeId, string body, TessageId tessageId, long? deliveryStreamSequenceNumber = null)
      {
         Type = typeId;
         TessageId = tessageId;
         Body = body;
         TessageTypeEnum = typeId.Type.TransportTessageType();
         DeliveryStreamSequenceNumber = deliveryStreamSequenceNumber;
      }
   }
}
