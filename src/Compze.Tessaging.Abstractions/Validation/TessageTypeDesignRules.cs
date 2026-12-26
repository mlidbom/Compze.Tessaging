using System.Reflection;
using Compze.Internals.SystemBX;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Validation._private;

namespace Compze.Tessaging.Validation;

///<summary>Checks that tessage types do not contradict themselves, such as a type that is both an<br/>
/// <see cref="ITommand"/> and an <see cref="ITevent"/>, or both an <see cref="IRemotableTessage"/> and an<br/>
/// <see cref="IStrictlyLocalTessage"/>.</summary>
///<remarks>Compze checks each type itself, but only when it is first used. To check all your tessage types, call<br/>
/// <see cref="AssertFulfilledByAllTessageTypesIn"/> in a test.</remarks>
public static class TessageTypeDesignRules
{
   ///<summary>Throws an exception that explains what is wrong if <paramref name="tessageType"/> violates a design<br/>
   /// rule.</summary>
   public static void AssertFulfilledBy(Type tessageType) => TessageTypeInspector.AssertValid(tessageType);

   ///<summary>Throws an exception that explains what is wrong if a handler cannot subscribe to<br/>
   /// <paramref name="teventType"/>. It must be an interface that extends <see cref="ITevent"/>, and must not<br/>
   /// violate any design rule.</summary>
   public static void AssertValidForSubscription(Type teventType) => TessageTypeInspector.AssertValidForSubscription(teventType);

   ///<summary>Throws an exception that describes every violation if any type in <paramref name="assemblies"/> that<br/>
   /// implements <see cref="ITessage"/> violates a design rule. It checks types of every accessibility, both<br/>
   /// interfaces and classes.</summary>
   public static void AssertFulfilledByAllTessageTypesIn(params IReadOnlyList<Assembly> assemblies)
   {
      var violations = assemblies.SelectMany(assembly => assembly.GetTypes())
                                 .Where(type => type.Is<ITessage>())
                                 .Select(FindViolation)
                                 .OfType<string>()
                                 .ToList();

      if(violations.Count != 0) throw new TessageTypeDesignViolationException(violations.Join($"{Environment.NewLine}{Environment.NewLine}"));
   }

   static string? FindViolation(Type tessageType)
   {
      try
      {
         AssertFulfilledBy(tessageType);
         return null;
      }
      catch(TessageTypeDesignViolationException designViolation) //Narrow catch for aggregation only: every violation in the swept assemblies is reported in one failure instead of one per run.
      {
         return designViolation.Violation;
      }
   }
}
