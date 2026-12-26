using System.Reflection;

namespace Compze.Tessaging._private.Routing;

partial class CovariantPosition
{
   sealed class TypeArgument : CovariantPosition
   {
      readonly Type _parameter;
      readonly Type[] _parameters;
      readonly Type[] _arguments;

      internal TypeArgument(Type genericType, Type parameter)
         : base(genericType, parameter.GenericParameterPosition, genericType.GetGenericArguments()[parameter.GenericParameterPosition])
      {
         _parameter = parameter;
         _parameters = genericType.GetGenericTypeDefinition().GetGenericArguments();
         _arguments = genericType.GetGenericArguments();
      }

      internal override bool CanBeReplacedWith(Type supertype, out Type? result)
      {
         result = null;
         if(IsRuledOut(supertype)) return false;

         result = ReplaceWith(supertype);
         return result != null || CanVarianceChange(supertype) || IsConstrainedTogetherWithAnotherReplaceableArgument();
      }

      Type? ReplaceWith(Type supertype)
      {
         Type[] arguments = [.._arguments];
         arguments[_parameter.GenericParameterPosition] = supertype;
         var definition = SurroundingType.GetGenericTypeDefinition();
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
         (_parameter.GenericParameterAttributes.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint) && !HasDefaultConstructor(supertype))
      || _parameter.GetGenericParameterConstraints().Any(constraint => IsRuledOutBy(constraint, supertype));

      static bool HasDefaultConstructor(Type type) => !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null;

      bool IsRuledOutBy(Type constraint, Type supertype)
      {
         //For a constraint such as 'where T : U': a type that can be converted to U's argument can also be converted to every type in U's own constraints.
         if(constraint.IsGenericParameter) return constraint.GetGenericParameterConstraints().Any(it => IsRuledOutBy(it, supertype));
         if(!constraint.ContainsGenericParameters) return !constraint.IsAssignableFrom(supertype);
         return !GetTypeAndSupertypes(supertype).Any(it => HasDefinitionOf(constraint, it) && CanConvertToArgumentsForParameter(supertype, constraint, it));
      }

      ///<summary>Whether <paramref name="supertype"/> satisfies the part of a <paramref name="constraint"/> such as <c>where T : IComparable&lt;T&gt;</c> that can be checked:<br/>
      /// it must be convertible to what <paramref name="implemented"/> has as the argument, unless that type parameter is covariant.</summary>
      ///<param name="supertype">What <see cref="_parameter"/> is replaced with.</param>
      ///<param name="constraint">A constraint that refers to type parameters.</param>
      ///<param name="implemented">The supertype of <paramref name="supertype"/> that has the generic type definition of <paramref name="constraint"/>.</param>
      bool CanConvertToArgumentsForParameter(Type supertype, Type constraint, Type implemented)
      {
         var constraintArguments = constraint.GetGenericArguments();
         var implementedArguments = implemented.GetGenericArguments();
         return constraint.GetGenericTypeDefinition().GetGenericArguments()
                          .Where(it => constraintArguments[it.GenericParameterPosition] == _parameter && !it.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Covariant))
                          .All(it => CanConvert(supertype, implementedArguments[it.GenericParameterPosition]));
      }

      ///<summary>Ignores the type arguments and the element type of <paramref name="to"/>, because variance can change them and those of <paramref name="from"/>.</summary>
      static bool CanConvert(Type from, Type to)
      {
         if(to.IsArray) return from.IsArray;
         return to.IsGenericType ? GetTypeAndSupertypes(from).Any(it => HasDefinitionOf(to, it)) : to.IsAssignableFrom(from);
      }

      static bool HasDefinitionOf(Type genericType, Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == genericType.GetGenericTypeDefinition();

      bool IsConstrainedTogetherWithAnotherReplaceableArgument()
      {
         var otherReplaceableParameters = GetReplaceableParameters(SurroundingType).Where(it => it != _parameter).ToList();
         return _parameters.SelectMany(GetParametersRelatedByEachConstraintOn)
                           .Any(related => related.Contains(_parameter) && related.Any(otherReplaceableParameters.Contains));
      }

      static IEnumerable<IReadOnlyList<Type>> GetParametersRelatedByEachConstraintOn(Type parameter) =>
         parameter.GetGenericParameterConstraints().Select(constraint => (IReadOnlyList<Type>)[parameter, ..GetTypeParametersIn(constraint)]);

      static IEnumerable<Type> GetTypeParametersIn(Type type)
      {
         if(type.IsGenericParameter) return [type];
         return type.IsArray ? GetTypeParametersIn(type.GetElementType()!) : type.GetGenericArguments().SelectMany(GetTypeParametersIn);
      }
   }
}
