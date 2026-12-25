using Compze.Abstractions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Serialization;
using Compze.SerializedData;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tessaging.TessageBus._private;

sealed class TessagingSerializer
{
   readonly ICompzeSerializer _serializer;
   readonly ICompzeSerializer _receivedTeventReader;

   internal static IComponentRegistrar RegisterWith(IComponentRegistrar registrar)
      => RequireSerializationTypeMappings(registrar)
        .Register(Singleton.For<TessagingSerializer>()
                           .CreatedBy((ITypeMap typeMap) => new TessagingSerializer(typeMap)));

   internal static IComponentRegistrar RequireSerializationTypeMappings(IComponentRegistrar registrar)
      => registrar
        .RequireMappedTypesFromAssemblyContaining<EntityId>()
        .RequireMappedTypesFromAssemblyContaining<IExactlyOnceTevent>()
        .RequireMappedTypesFromAssemblyContaining<TessagingSerializer>();

   internal TessagingSerializer(ITypeMap typeMap) : this(ICompzeSerializer.For(typeMap), ICompzeSerializer.SkippingUnknownMembers(typeMap)) {}

   TessagingSerializer(ICompzeSerializer serializer, ICompzeSerializer receivedTeventReader)
   {
      _serializer = serializer;
      _receivedTeventReader = receivedTeventReader;
   }

   internal static TessagingSerializer At(SerializedDataVersions versions, ITypeMap typeMap) =>
      new(ICompzeSerializer.At(versions, typeMap), ICompzeSerializer.SkippingUnknownMembersAt(versions, typeMap));

   internal string SerializeTessage(ITessage tessage) => _serializer.Serialize(tessage);

   internal ITessage DeserializeTessage(Type tessageType, string json) => (ITessage)_serializer.Deserialize(tessageType, json)!;

   internal ITevent DeserializeReceivedTevent(Type teventType, string json) => (ITevent)_receivedTeventReader.Deserialize(teventType, json)!;
}
