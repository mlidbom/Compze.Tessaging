using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class TestingPackageDependenciesPolicy
{
   [XF] public static void The_hosting_testing_packages_restore_no_concrete_providers() =>
      HostingTestingPackages.SelectMany(package => DependencyPaths.Find(package, IsConcreteProvider))
        .Must().SequenceEqual(Array.Empty<string>());

   const string DbPoolPrefix = "Compze.DbPool.";
   static readonly string[] NonProviderDbPoolPackages = ["Compze.DbPool.Service", "Compze.DbPool.ServiceClient"];

   static bool IsDbPoolProvider(string package) =>
      package.StartsWith(DbPoolPrefix, StringComparison.OrdinalIgnoreCase) && !NonProviderDbPoolPackages.Contains(package, StringComparer.OrdinalIgnoreCase);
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
