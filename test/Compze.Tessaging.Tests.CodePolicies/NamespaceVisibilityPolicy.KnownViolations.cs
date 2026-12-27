namespace Compze.Tessaging.Tests.CodePolicies;

public static partial class NamespaceVisibilityPolicy
{
   static class KnownViolations
   {
      public static readonly IReadOnlyList<string> PublicTypesInInternalOrPrivateNamespaces =
      [
      ];

      public static readonly IReadOnlyList<string> InternalTopLevelTypesOutsideInternalOrPrivateSections =
      [
      ];
   }
}
