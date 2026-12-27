using Compze.Abstractions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Serialization;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tessaging.Typermedia._private;

sealed class TypermediaSerializer
{
   readonly ICompzeSerializer _serializer;
   readonly ICompzeSerializer _resultReader;

   internal static IComponentRegistrar RegisterWith(IComponentRegistrar registrar)
      => registrar
        .RequireMappedTypesFromAssemblyContaining<EntityId>()
        .RequireMappedTypesFromAssemblyContaining<IExactlyOnceTevent>()
        .Register(Singleton.For<TypermediaSerializer>()
                           .CreatedBy((ITypeMap typeMap) => new TypermediaSerializer(typeMap)));

   TypermediaSerializer(ITypeMap typeMap)
   {
      _serializer = ICompzeSerializer.For(typeMap);
      _resultReader = ICompzeSerializer.SkippingUnknownMembers(typeMap);
   }

   internal string SerializeTessage(ITypermediaTessage tessage) => _serializer.Serialize(tessage);
   internal ITypermediaTessage DeserializeTessage(Type tessageType, string json) => (ITypermediaTessage)_serializer.Deserialize(tessageType, json)!;

   internal string SerializeResult(object result, Type resultType) => _serializer.Serialize(result, resultType);
   internal object DeserializeResult(Type resultType, string json) => _resultReader.Deserialize(resultType, json)!;
}
