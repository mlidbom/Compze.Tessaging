using System.Collections.Concurrent;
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
      //Whether a type can be at its position in a subscription is determined from these three alone, so visiting each combination once leaves nothing out.
      readonly HashSet<(Type Type, Type? SurroundingType, int? Index)> _visited = [];
      readonly HashSet<string> _typeIds = [];

      internal Walk(Type publishedWrapperType, ITypeMap typeMap)
      {
         _publishedWrapperType = publishedWrapperType;
         _typeMap = typeMap;
      }

      internal IReadOnlyList<string> GetMappedTypeIds()
      {
         foreach(var subscription in CovariantPosition.GetTypeAndSupertypes(_publishedWrapperType).Where(IsSubscription))
            AssertMapped(subscription, position: null);
         return [.._typeIds];
      }

      static bool IsSubscription(Type type) => type.Is<IPublisherTevent<IRemotableTevent>>();

      ///<param name="type">A type that is a subscription, or that can be a part of one.</param>
      ///<param name="position">The position where <paramref name="type"/> can be, or null if <paramref name="type"/> is itself the subscription.</param>
      void AssertMapped(Type type, CovariantPosition? position)
      {
         if(!_visited.Add((type, position?.SurroundingType, position?.Index))) return;

         AddMappedTypeId(type);
         if(type.IsArray)
            foreach(var frameworkType in CovariantPosition.GetFrameworkTypesFromArrayConversions(type)) AddMappedTypeId(frameworkType);

         if(CovariantPosition.FindContravariantParameterWithReplaceableArgument(type) is {} contravariantParameter)
            throw new InvalidOperationException(FormatContravarianceError(type, contravariantParameter));

         foreach(var innerPosition in CovariantPosition.GetPositionsIn(type))
            foreach(var supertype in innerPosition.GetTypeAndSupertypes().Where(it => CanBePartOfSubscription(it, innerPosition, position)))
               AssertMapped(supertype, innerPosition);
      }

      void AddMappedTypeId(Type type)
      {
         State.Assert(_typeMap.TryGetId(type, out var typeId), () => FormatUnmappedTypeError(FindUnmappedType(type)));
         _typeIds.Add(typeId._assert().NotNull().CanonicalString);
      }

      ///<summary>Never false for a type that belongs in the type closure, because a subscriber could then miss the tevent without an exception.<br/>
      /// It can be true for a type that doesn't, such as one that only a constraint further out makes impossible. The endpoint must then map that type too.</summary>
      static bool CanBePartOfSubscription(Type supertype, CovariantPosition position, CovariantPosition? surroundingPosition)
      {
         if(!position.CanBeReplacedWith(supertype, out var surroundingType)) return false;
         if(surroundingType == null) return true;
         return surroundingPosition?.CanBeReplacedWith(surroundingType, out _) ?? IsSubscription(surroundingType);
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
       + "An endpoint must map every type in the type closure of a tevent that it publishes. The type closure contains every type that a subscription matching the tevent can contain, including the types in the tevent's type hierarchy and the type arguments of its interfaces. "
       + "Another endpoint can subscribe to the tevent through any of them. If this endpoint does not map the type, it cannot resolve that subscription, and would never deliver the tevent to the subscriber. "
       + $"Declare the type mappings of {unmappedType.Assembly.GetName().Name} on this endpoint (RequireMappedTypesFromAssemblyContaining), and make sure that the assembly's type mapper maps {unmappedType.Name}.";

      string FormatContravarianceError(Type genericType, Type contravariantParameter) =>
         $"{PublishedTeventTypeName} cannot be published to other endpoints, because the type parameter {contravariantParameter.Name} of {genericType.GetGenericTypeDefinition().FullName}, in the tevent's type closure, is contravariant. "
       + $"A subscription could use any type derived from {genericType.GetGenericArguments()[contravariantParameter.GenericParameterPosition].FullName}, in any assembly, as the type argument, so an endpoint cannot determine which subscriptions the tevent matches. "
       + "Declare the type parameter as covariant (out) or invariant.";
   }
}
