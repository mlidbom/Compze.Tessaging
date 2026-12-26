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
            foreach(var frameworkType in CovariantPosition.GetFrameworkTypesInConversionsOf(type)) AddMappedTypeId(frameworkType);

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
         $"Publishing {PublishedTeventTypeName} to other endpoints requires this endpoint to map every type in the tevent's type-closure, the types in its type hierarchy, its interfaces' type arguments included, that a subscription matching the tevent can be built from: "
       + $"this endpoint has no type mapping for {unmappedType.FullName}, from the assembly {unmappedType.Assembly.GetName().Name}. "
       + "Another endpoint may subscribe to the tevent through that type, and this endpoint, unable to resolve that subscription, would never deliver the tevent to it. "
       + $"Declare the type mappings of {unmappedType.Assembly.GetName().Name} on this endpoint (RequireMappedTypesFromAssemblyContaining), and make sure its type mapper maps {unmappedType.Name}.";

      string FormatContravarianceError(Type genericType, Type contravariantParameter) =>
         $"Publishing {PublishedTeventTypeName} to other endpoints is not supported: the type parameter {contravariantParameter.Name} of {genericType.GetGenericTypeDefinition().FullName}, in the tevent's type-closure, is contravariant. "
       + $"A subscription may then replace {genericType.GetGenericArguments()[contravariantParameter.GenericParameterPosition].FullName} with any type derived from it, in any assembly, so no endpoint can know which subscriptions the tevent matches. "
       + "Declare the type parameter covariant (out) or invariant.";
   }
}
