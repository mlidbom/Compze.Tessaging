namespace Compze.Tessaging.Tests.CodePolicies.Infrastructure;

static class TypeNestingBX
{
   extension(Type @this)
   {
      public IEnumerable<Type> GetSelfAndNestedTypes()
      {
         var outermostType = @this;
         return outermostType.Assembly.GetTypes().Where(type => IsSameOrNestedType(type, outermostType));
      }
   }

   static bool IsSameOrNestedType(Type type, Type outermostType) => type == outermostType || (type.DeclaringType is {} declaringType && IsSameOrNestedType(declaringType, outermostType));
}
