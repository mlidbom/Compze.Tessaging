using System.Reflection;
using Compze.Internals.SystemBX.ReflectionBX;

namespace Compze.Tessaging._private.Routing;

///<summary>The position of a type in <see cref="SurroundingType"/>, as a type argument or as the element type of an array, where covariance allows a<br/>
/// subscription to replace it with a supertype of it.</summary>
abstract partial class CovariantPosition
{
   readonly Type _type;

   CovariantPosition(Type surroundingType, int index, Type type)
   {
      SurroundingType = surroundingType;
      Index = index;
      _type = type;
   }

   internal static IEnumerable<CovariantPosition> GetPositionsIn(Type type)
   {
      if(type.IsArray) return type.GetElementType()!.IsValueType ? [] : [new ArrayElement(type)];
      return GetReplaceableParameters(type).Where(it => it.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Covariant))
                                           .Select(it => new TypeArgument(type, it));
   }

   internal static Type? FindContravariantParameterWithReplaceableArgument(Type genericType) =>
      GetReplaceableParameters(genericType).FirstOrDefault(it => it.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Contravariant));

   internal Type SurroundingType { get; }
   internal int Index { get; }

   internal IEnumerable<Type> GetTypeAndSupertypes() => GetTypeAndSupertypes(_type);

   ///<summary>False only if the type at this position can't be replaced with <paramref name="supertype"/>, nor with any type that variance can make of<br/>
   /// <paramref name="supertype"/>, even if the types at the other positions are replaced too. When that can't be determined, it is true.</summary>
   ///<param name="supertype">A supertype of the type at this position.</param>
   ///<param name="result"><see cref="SurroundingType"/> with only the type at this position replaced, or null if the constraints don't allow that type.</param>
   internal abstract bool CanBeReplacedWith(Type supertype, out Type? result);

   static bool CanVarianceChange(Type type) => type.IsArray || GetReplaceableParameters(type).Any();

   ///<summary>The type parameters of <paramref name="type"/> whose arguments variance can replace: it can't replace an argument that is a value type.</summary>
   static IEnumerable<Type> GetReplaceableParameters(Type type)
   {
      if(!type.IsGenericType) return [];

      var arguments = type.GetGenericArguments();
      return type.GetGenericTypeDefinition().GetGenericArguments()
                 .Where(it => (it.GenericParameterAttributes & GenericParameterAttributes.VarianceMask) != GenericParameterAttributes.None
                           && !arguments[it.GenericParameterPosition].IsValueType);
   }

   ///<summary>For an array, this doesn't include the types that it can be converted to only because its element type can be converted.<br/>
   /// <see cref="GetPositionsIn"/> and <see cref="GetFrameworkTypesFromArrayConversions"/> lead to the parts of those.</summary>
   internal static IEnumerable<Type> GetTypeAndSupertypes(Type type) =>
      [..type.ClassInheritanceChain(), ..(type.IsInterface ? [typeof(object)] : Type.EmptyTypes), ..type.GetInterfaces()];

   static readonly Type[] IntegerTypes = [typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(nint), typeof(nuint)];

   ///<summary><paramref name="arrayType"/> can be converted to types that contain .NET types to which none of its positions leads.<br/>
   /// This returns those .NET types. For example, <c>Derived[]</c> can be converted to <c>IList&lt;Base&gt;</c>, although <see cref="IList{T}"/> is<br/>
   /// invariant, and <c>int[]</c> to <c>uint[]</c>.</summary>
   internal static IEnumerable<Type> GetFrameworkTypesFromArrayConversions(Type arrayType)
   {
      //review: The runtime also converts an array of integers or enums to an array of any enum with the same underlying type, such as int[] to DayOfWeek[], although
      //   C# doesn't. That enum can be in any assembly, so an endpoint that doesn't map it can't know of a subscription to a tevent with such an array.
      var vector = arrayType.GetElementType()!.MakeArrayType();
      return [..arrayType.GetInterfaces(), ..IntegerTypes.Where(it => it.MakeArrayType().IsAssignableFrom(vector))];
   }
}
