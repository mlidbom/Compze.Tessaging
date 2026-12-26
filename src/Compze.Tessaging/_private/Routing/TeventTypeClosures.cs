using System.Collections.Concurrent;
using System.Reflection;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Routing;

class TeventTypeClosures
{
   internal static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(Singleton.For<TeventTypeClosures>().CreatedBy((ITypeMap typeMap) => new TeventTypeClosures(typeMap)));

   readonly ITypeMap _typeMap;
   readonly ConcurrentDictionary<Type, IReadOnlyList<string>> _mappedTypeIdsByWrapperType = new();
   readonly ConcurrentDictionary<Type, TeventTypeClosure> _closuresByWrapperType = new();

   TeventTypeClosures(ITypeMap typeMap) => _typeMap = typeMap;

   internal void AssertTypeClosureMapped(Type publishedWrapperType) => GetMappedTypeIds(publishedWrapperType);

   internal TeventTypeClosure GetTypeClosure(Type publishedWrapperType) =>
      _closuresByWrapperType.GetOrAdd(publishedWrapperType, static (type, @this) => new TeventTypeClosure(@this.GetMappedTypeIds(type)), this);

   IReadOnlyList<string> GetMappedTypeIds(Type publishedWrapperType) =>
      _mappedTypeIdsByWrapperType.GetOrAdd(publishedWrapperType, static (type, typeMap) => new Walk(type, typeMap).GetMappedTypeIds(), _typeMap);

   class Walk
   {
      readonly Type _publishedWrapperType;
      readonly ITypeMap _typeMap;
      readonly HashSet<Type> _visited = [];
      readonly List<string> _typeIds = [];

      internal Walk(Type publishedWrapperType, ITypeMap typeMap)
      {
         _publishedWrapperType = publishedWrapperType;
         _typeMap = typeMap;
      }

      internal IReadOnlyList<string> GetMappedTypeIds()
      {
         AssertMatchingSupertypesMapped(_publishedWrapperType, buildSubscription: candidate => candidate);
         return _typeIds;
      }

      void AssertMatchingSupertypesMapped(Type type, Func<Type, Type?> buildSubscription)
      {
         foreach(var supertype in GetTypeAndSupertypes(type))
         {
            if(buildSubscription(supertype) is not {} subscription || !subscription.Is<IPublisherTevent<IRemotableTevent>>()) continue;
            if(!_visited.Add(supertype)) continue;

            State.Assert(_typeMap.TryGetId(supertype, out var typeId), () => FormatUnmappedTypeError(FindUnmappedType(supertype)));
            _typeIds.Add(typeId._assert().NotNull().CanonicalString);
            if(supertype.IsGenericType) AssertVariantArgumentsMapped(supertype, buildSubscription);
         }
      }

      void AssertVariantArgumentsMapped(Type genericType, Func<Type, Type?> buildSubscription)
      {
         var definition = genericType.GetGenericTypeDefinition();
         var parameters = definition.GetGenericArguments();
         var arguments = genericType.GetGenericArguments();
         foreach(var parameter in parameters)
         {
            var position = parameter.GenericParameterPosition;
            if(arguments[position].IsValueType) continue;

            switch(parameter.GenericParameterAttributes & GenericParameterAttributes.VarianceMask)
            {
               case GenericParameterAttributes.Covariant:
                  AssertMatchingSupertypesMapped(arguments[position], buildSubscription: candidate => SatisfiesTypeParameterConstraints(parameter, candidate)
                                                                                                                 ? buildSubscription(definition.MakeGenericType([..arguments[..position], candidate, ..arguments[(position + 1)..]]))
                                                                                                                 : null);
                  break;
               case GenericParameterAttributes.Contravariant:
                  throw new InvalidOperationException(FormatContravarianceError(genericType, parameter));
            }
         }
      }

      static bool SatisfiesTypeParameterConstraints(Type parameter, Type candidate) =>
         parameter.GetGenericParameterConstraints()
                  .Where(constraint => !constraint.ContainsGenericParameters)
                  .All(constraint => constraint.IsAssignableFrom(candidate));

      static IEnumerable<Type> GetTypeAndSupertypes(Type type)
      {
         for(var baseType = type; baseType != null; baseType = baseType.BaseType)
            yield return baseType;
         foreach(var implementedInterface in type.GetInterfaces())
            yield return implementedInterface;
      }

      Type FindUnmappedType(Type type)
      {
         while(true)
         {
            if(type.IsArray)
            {
               type = type.GetElementType()!;
               continue;
            }

            if(!type.IsGenericType) return type;

            var unmappedArgument = type.GetGenericArguments().FirstOrDefault(argument => !_typeMap.TryGetId(argument, out _));
            if(unmappedArgument == null) return type.GetGenericTypeDefinition();

            type = unmappedArgument;
         }
      }

      string PublishedTeventTypeName => _publishedWrapperType.GetFullNameCompilable();

      string FormatUnmappedTypeError(Type unmappedType) =>
         $"{PublishedTeventTypeName} cannot be published to other endpoints, because this endpoint has no type mapping for {unmappedType.FullName}, from the assembly {unmappedType.Assembly.GetName().Name}. "
       + "An endpoint must map every type in the type closure of a tevent that it publishes: all types in the tevent's type hierarchy, including the type arguments of its interfaces. "
       + "Another endpoint can subscribe to the tevent through any of these types. If this endpoint does not map the type, it cannot resolve that subscription, and would never deliver the tevent to the subscriber. "
       + $"Declare the type mappings of {unmappedType.Assembly.GetName().Name} on this endpoint (RequireMappedTypesFromAssemblyContaining), and make sure that the assembly's type mapper maps {unmappedType.Name}.";

      string FormatContravarianceError(Type genericType, Type contravariantParameter) =>
         $"{PublishedTeventTypeName} cannot be published to other endpoints, because the type parameter {contravariantParameter.Name} of {genericType.GetGenericTypeDefinition().FullName}, in the tevent's type closure, is contravariant. "
       + $"A subscription could use any type derived from {genericType.GetGenericArguments()[contravariantParameter.GenericParameterPosition].FullName}, in any assembly, as the type argument, so an endpoint cannot determine which subscriptions the tevent matches. "
       + "Declare the type parameter as covariant (out) or invariant.";
   }
}
