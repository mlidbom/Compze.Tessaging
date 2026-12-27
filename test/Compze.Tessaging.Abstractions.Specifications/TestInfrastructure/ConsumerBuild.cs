using Compze.Abstractions;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.Infrastructure.ConsumerProjects;

namespace Compze.Tessaging.Abstractions.Specifications.TestInfrastructure;

static class ConsumerBuild
{
   static readonly ConsumerCompiler Compiler =
      new(imports: """
                   using System;
                   using Compze.Abstractions;
                   using Compze.Tessaging.TessageBus;
                   using Compze.Tessaging.TessageTypes;

                   """,
          assemblies: [typeof(ITevent).Assembly, typeof(EntityId).Assembly],
          analyzerAssemblies: [AnalyzerAssembly.FromTestOutput("Compze.Tessaging.Abstractions.Analyzers.dll")]);

   public static Task<IReadOnlyList<string>> GetTeventNestingWarningsAsync(string code) => Compiler.GetPackageWarningsAsync(code);

   public static Task<IReadOnlyList<string>> GetSdkWarningsAsync(string code) => Compiler.GetSdkWarningsAsync(code);
}
