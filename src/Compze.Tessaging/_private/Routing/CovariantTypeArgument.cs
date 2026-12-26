using System.Reflection;
using Compze.Internals.SystemBX.ReflectionBX;

namespace Compze.Tessaging._private.Routing;

///<summary>A type argument of <see cref="GenericType"/> that covariance allows a subscription to replace with a supertype of it.</summary>
class CovariantTypeArgument
{
   readonly Type[] _parameters;
   readonly Type[] _arguments;

   CovariantTypeArgument(Type genericType, Type parameter)
   {
      GenericType = genericType;
      Parameter = parameter;
      _parameters = genericType.GetGenericTypeDefinition().GetGenericArguments();
      _arguments = genericType.GetGenericArguments();
   }

   internal static IEnumerable<CovariantTypeArgument> GetArgumentsOf(Type genericType) =>
      GetReplaceableParameters(genericType).Where(it => it.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Covariant))
                                           .Select(it => new CovariantTypeArgument(genericType, it));

   internal static Type? FindContravariantParameterWithReplaceableArgument(Type genericType) =>
      GetReplaceableParameters(genericType).FirstOrDefault(it => it.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Contravariant));

   internal Type GenericType { get; }
   internal Type Parameter { get; }

   internal IEnumerable<Type> GetTypeAndSupertypes() => GetTypeAndSupertypes(_arguments[Parameter.GenericParameterPosition]);

   ///<summary>False only if this argument can't be replaced with <paramref name="supertype"/>, nor with any type that variance can make of<br/>
   /// <paramref name="supertype"/>, even if the other arguments are replaced too. When that can't be determined, it is true.</summary>
   ///<param name="supertype">A supertype of this argument.</param>
   ///<param name="result"><see cref="GenericType"/> with only this argument replaced, or null if the constraints don't allow that type.</param>
   internal bool CanBeReplacedWith(Type supertype, out Type? result)
   {
      result = null;
      if(IsRuledOut(supertype)) return false;

      result = ReplaceWith(supertype);
      return result != null || GetReplaceableParameters(supertype).Any() || IsConstrainedTogetherWithAnotherReplaceableArgument();
   }

   Type? ReplaceWith(Type supertype)
   {
      Type[] arguments = [.._arguments];
      arguments[Parameter.GenericParameterPosition] = supertype;
      var definition = GenericType.GetGenericTypeDefinition();
      try
      {
         return definition.MakeGenericType(arguments);
      }
      catch(ArgumentException) //The arguments violate a constraint. .NET has no method that checks the constraints without throwing.
      {
         return null;
      }
   }

   ///<summary>Whether <paramref name="supertype"/> violates a constraint in a way that neither variance nor other arguments can change.</summary>
   bool IsRuledOut(Type supertype) =>
      (Parameter.GenericParameterAttributes.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint) && !HasDefaultConstructor(supertype))
   || Parameter.GetGenericParameterConstraints().Any(constraint => IsRuledOutBy(constraint, supertype));

   static bool HasDefaultConstructor(Type type) => !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null;

   bool IsRuledOutBy(Type constraint, Type supertype)
   {
      //A type that converts to the other argument also converts to everything that the other argument must convert to.
      if(constraint.IsGenericParameter) return constraint.GetGenericParameterConstraints().Any(it => IsRuledOutBy(it, supertype));
      if(!constraint.ContainsGenericParameters) return !constraint.IsAssignableFrom(supertype);
      return !GetTypeAndSupertypes(supertype).Any(it => HasDefinitionOf(constraint, it) && CanConvertToArgumentsForParameter(supertype, constraint, it));
   }

   ///<summary>Whether <paramref name="supertype"/> satisfies the part of a <paramref name="constraint"/> such as <c>where T : IComparable&lt;T&gt;</c> that can be checked:<br/>
   /// it must be convertible to what <paramref name="implemented"/> has as the argument, unless that type parameter is covariant.</summary>
   ///<param name="supertype">What <see cref="Parameter"/> is replaced with.</param>
   ///<param name="constraint">A constraint that refers to type parameters.</param>
   ///<param name="implemented">The supertype of <paramref name="supertype"/> that has the generic type definition of <paramref name="constraint"/>.</param>
   bool CanConvertToArgumentsForParameter(Type supertype, Type constraint, Type implemented)
   {
      var constraintArguments = constraint.GetGenericArguments();
      var implementedArguments = implemented.GetGenericArguments();
      return constraint.GetGenericTypeDefinition().GetGenericArguments()
                       .Where(it => constraintArguments[it.GenericParameterPosition] == Parameter && !it.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Covariant))
                       .All(it => CanConvert(supertype, implementedArguments[it.GenericParameterPosition]));
   }

   ///<summary>Ignores the type arguments of <paramref name="to"/>, because variance can change them and those of <paramref name="from"/>.</summary>
   static bool CanConvert(Type from, Type to) => to.IsGenericType ? GetTypeAndSupertypes(from).Any(it => HasDefinitionOf(to, it)) : to.IsAssignableFrom(from);

   static bool HasDefinitionOf(Type genericType, Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == genericType.GetGenericTypeDefinition();

   bool IsConstrainedTogetherWithAnotherReplaceableArgument()
   {
      var otherReplaceableParameters = GetReplaceableParameters(GenericType).Where(it => it != Parameter).ToList();
      return _parameters.SelectMany(GetParametersRelatedByEachConstraintOn)
                        .Any(related => related.Contains(Parameter) && related.Any(otherReplaceableParameters.Contains));
   }

   static IEnumerable<IReadOnlyList<Type>> GetParametersRelatedByEachConstraintOn(Type parameter) =>
      parameter.GetGenericParameterConstraints().Select(constraint => (IReadOnlyList<Type>)[parameter, ..GetTypeParametersIn(constraint)]);

   static IEnumerable<Type> GetTypeParametersIn(Type type)
   {
      if(type.IsGenericParameter) return [type];
      return type.IsArray ? GetTypeParametersIn(type.GetElementType()!) : type.GetGenericArguments().SelectMany(GetTypeParametersIn);
   }

   ///<summary>The type parameters of <paramref name="type"/> whose arguments variance can replace: it can't replace an argument that is a value type.</summary>
   static IEnumerable<Type> GetReplaceableParameters(Type type)
   {
      if(!type.IsGenericType) return [];

      var arguments = type.GetGenericArguments();
      return type.GetGenericTypeDefinition().GetGenericArguments()
                 .Where(it => (it.GenericParameterAttributes & GenericParameterAttributes.VarianceMask) != GenericParameterAttributes.None
                           && !arguments[it.GenericParameterPosition].IsValueType);
   }

   internal static IEnumerable<Type> GetTypeAndSupertypes(Type type)
   {
      //bug: An array also converts to an array of each supertype of its element type, which is missing here. So an endpoint that publishes a tevent of
      //   ITevent<Derived[]>, declared as ITevent<out T> where T : IList, isn't required to map Base. If it doesn't, a subscriber to ITevent<Base[]> misses the
      //   tevent without an exception. Without such a constraint Base is found, through IReadOnlyList<Derived>.
      return [..type.ClassInheritanceChain(), ..type.GetInterfaces()];
   }
}
