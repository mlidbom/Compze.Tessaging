using System.Reflection;
using System.Runtime.CompilerServices;
using Compze.Must;
using Compze.SystemBX;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static partial class ProductionComponentSubstitutionPolicy
{
   [XF] public static void No_test_project_declares_its_own_implementation_of_an_abstraction_Compze_implements()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();

      var implementationByAbstraction = GetCompzeImplementationsByAbstraction();

      var violations = TestAssemblies()
                      .SelectMany(assembly => assembly.GetTypes()
                                                      .Where(type => !type.IsInterface
                                                                  && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
                                                                  && !KnownViolations.TestDoublesForProductionComponents.Contains(type.FullName))
                                                      .SelectMany(type => FindComponentSubstitutions(type, implementationByAbstraction)))
                      .Distinct()
                      .Order(StringComparer.Ordinal)
                      .ToList();

      violations.Must().SequenceEqual(Array.Empty<string>());
   }

   static readonly Type[] ConsumerExtensionPoints =
   [
      typeof(TessageTypes.ITessage),                        // every tevent, tommand and tuery
      typeof(Compze.Abstractions.IEntity),                            // the domain's entities
      typeof(TessageBus.AtLeastOnce.IRetryPolicy<>),                  // the domain decides when to retry its own work outside the database
      typeof(Endpoints.IEndpointEnvironment),               // what depends on where an endpoint is deployed: its transport, its discovery and its domain database
      typeof(Endpoints.EndpointDeclaration<>),              // the declaration of an endpoint: its identity and its handlers
      typeof(Endpoints.IEndpointIdentity),                  // an endpoint's name and id
      typeof(Endpoints.Discovery.IEndpointRegistry),        // an application's own registry, needed only to specify such a registry. Every other specification uses one of ours, such as TemporaryEndpointRegistry
      typeof(Compze.TypeIdentifiers.IAssemblyTypeMapper),                    // an assembly's declaration of the persistent names of its types
      typeof(Compze.DependencyInjection.Abstractions.IComponentSet<>),       // a set of components registered together
      typeof(Compze.Internals.Logging.ILogBackend),                          // the logging backend log statements are written to
      typeof(Compze.Internals.SystemBX.IStaticInstancePropertySingleton<>),  // a type reached through a static Instance property
      typeof(Compze.Threading.Interprocess.ResourceAccess.IInterprocessObjectSerializer<>) // how an interprocess object crosses the process boundary
   ];

   static IEnumerable<string> FindComponentSubstitutions(Type testType, Dictionary<Type, Type> implementationByAbstraction)
   {
      var implementedAbstractions = GetImplementedCompzeAbstractions(testType).ToList();
      if(implementedAbstractions.Intersect(ConsumerExtensionPoints).Any()) return [];

      return MostDerived(implementedAbstractions)
            .Where(implementationByAbstraction.ContainsKey)
            .Select(abstraction => $"{testType.FullName} implements {abstraction.FullName}, which Compze implements: {implementationByAbstraction[abstraction].FullName}");
   }

   static IEnumerable<Type> MostDerived(IReadOnlyList<Type> abstractions) =>
      abstractions.Where(abstraction => !abstractions.Any(other => other != abstraction && GetImplementedCompzeAbstractions(other).Contains(abstraction)));

   static IEnumerable<Assembly> TestAssemblies() =>
      AppDomain.CurrentDomain.AllCompzeAssemblies().Where(assembly => CompzeRepository.IsTestProject(assembly.GetName().Name!));

   static Dictionary<Type, Type> GetCompzeImplementationsByAbstraction()
   {
      var implementationByAbstraction = new Dictionary<Type, Type>();
      foreach(var implementation in AppDomain.CurrentDomain.AllCompzeLibraryTypes().Where(type => type is { IsAbstract: false, IsInterface: false }))
         foreach(var abstraction in GetImplementedCompzeAbstractions(implementation).Where(abstraction => abstraction.IsVisible))
            implementationByAbstraction.TryAdd(abstraction, implementation);

      return implementationByAbstraction;
   }

   static IEnumerable<Type> GetImplementedCompzeAbstractions(Type type) =>
      type.GetInterfaces()
          .Concat(GetBaseClasses(type))
          .Where(IsDeclaredByCompzeLibrary)
          .Select(abstraction => abstraction.IsGenericType ? abstraction.GetGenericTypeDefinition() : abstraction);

   static IEnumerable<Type> GetBaseClasses(Type type)
   {
      for(var baseClass = type.BaseType; baseClass is not null && baseClass != typeof(object); baseClass = baseClass.BaseType)
         yield return baseClass;
   }

   static bool IsDeclaredByCompzeLibrary(Type type)
   {
      var declaringAssembly = type.Assembly.GetName().Name!;
      return declaringAssembly.StartsWithOrdinal("Compze.") && !CompzeRepository.IsTestProject(declaringAssembly);
   }
}
