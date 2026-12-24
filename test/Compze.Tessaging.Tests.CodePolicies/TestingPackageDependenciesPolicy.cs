using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

///<summary>A consumer restoring a neutral testing package must choose its own SQL, container and transport implementations.
/// A DbPool provider package is one engine's: the DbPool service, which owns an instance of every engine, and its client, which the server
/// providers share, are no providers.</summary>
public static class TestingPackageDependenciesPolicy
{
   [XF] public static void The_hosting_testing_packages_restore_no_concrete_providers() =>
      HostingTestingPackages.SelectMany(package => DependencyPaths.Find(package, IsConcreteProvider))
        .Must().SequenceEqual(Array.Empty<string>());

   const string DbPoolPrefix = "Compze.DbPool.";
   static readonly string[] NonProviderDbPoolPackages = ["Compze.DbPool.Service", "Compze.DbPool.ServiceClient"];

   static bool IsDbPoolProvider(string package) =>
      package.StartsWith(DbPoolPrefix, StringComparison.OrdinalIgnoreCase) && !NonProviderDbPoolPackages.Contains(package, StringComparer.OrdinalIgnoreCase);
   ///<summary>The prefixes of the SQL packages, each followed by an engine, such as <c>PostgreSql</c>, or by <c>Common</c>, which is no engine's.</summary>
   static readonly string[] SqlPrefixes = ["Compze.Sql.", "Compze.Internals.Sql."];
   static readonly string[] HostingTestingPackages = ["Compze.Hosting.Testing", "Compze.Tessaging.Hosting.Testing"];

   static readonly HashSet<string> OtherImplementations = new(StringComparer.OrdinalIgnoreCase)
   {
      "Microsoft.AspNetCore.App", "Autofac", "Microsoft.Extensions.DependencyInjection"
   };

   static readonly Dictionary<string, string> EngineByDriver = new(StringComparer.OrdinalIgnoreCase)
   {
      ["Microsoft.Data.SqlClient"] = "MicrosoftSql", ["System.Data.SqlClient"] = "MicrosoftSql",
      ["MySqlConnector"] = "MySql", ["MySql.Data"] = "MySql",
      ["Npgsql"] = "PostgreSql"
   };

   static bool IsConcreteProvider(string package) =>
      FindSqlEngine(package) is not null
      || (package.StartsWith("Compze.DependencyInjection.", StringComparison.OrdinalIgnoreCase)
       && !package.Equals("Compze.DependencyInjection.Extensions.Hosting", StringComparison.OrdinalIgnoreCase))
      || package.StartsWith("Compze.Tessaging.Transport.", StringComparison.OrdinalIgnoreCase)
      || OtherImplementations.Contains(package);

   static string? FindSqlEngine(string package)
   {
      if(IsDbPoolProvider(package)) return package[DbPoolPrefix.Length..];
      foreach(var prefix in SqlPrefixes)
         if(package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !package.Equals(prefix + "Common", StringComparison.OrdinalIgnoreCase))
            return package[prefix.Length..];
      return EngineByDriver.GetValueOrDefault(package);
   }
}
