using Compze.Abstractions;
using Compze.SerializedData;
using Compze.Tessaging.SerializedDataMigrations.Specifications.TheStoredTypes;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

[assembly: SerializedDataVersion(ApplicationBuilds.Version1)]
[assembly: AssemblyTypeMapper(typeof(ApplicationBuilds.TypeIds))]

namespace Compze.Tessaging.SerializedDataMigrations.Specifications.TheStoredTypes;

static class ApplicationBuilds
{
   internal const int Version1 = 1;

   internal static ITypeMap CreateTypeMap(int version, params Type[] excludedTypes)
   {
      //hack: TypeMapBuilder maps an assembly's types only through the assembly's one IAssemblyTypeMapper, so the type maps of the two builds
      //   come from one mapper, which maps the types of the build whose type map this flow builds: a value of this flow alone, which no other
      //   thread sees. Don't copy it: an application's builds are separate assemblies.
      TypeIds.CurrentBuild.Value = new BuildMappingContext(version, excludedTypes);
      try
      {
         return new TypeMapBuilder().MapTypesFromAssemblyContaining<EntityId>()
                                    .MapTypesFromAssemblyContaining<IExactlyOnceTevent>()
                                    .MapTypesFromAssemblyContaining<ExactlyOnceEndpoint>()
                                    .MapTypesFromAssembly(typeof(ApplicationBuilds).Assembly)
                                    .Build();
      }
      finally
      {
         TypeIds.CurrentBuild.Value = null;
      }
   }

   internal static string AssemblyName => typeof(ApplicationBuilds).Assembly.GetName().Name!;

#pragma warning disable CA1812 // Instantiated through the [assembly: AssemblyTypeMapper(typeof(...))] attribute.
   internal sealed class TypeIds : IAssemblyTypeMapper
#pragma warning restore CA1812
   {
      internal static readonly AsyncLocal<BuildMappingContext?> CurrentBuild = new();

      public void Map(IAssemblyTypeMappingRegistrar map)
      {
         var build = CurrentBuild.Value ?? new BuildMappingContext(Version1, []);
         map.Map<IReceiptTevent>("e3b1c2d4-5f60-4718-9a2b-3c4d5e6f7a04");
         if(build.Version == 0)
         {
            MapUnlessExcluded<ReceiptAsOfVersion0>("5e4d3c2b-1a09-4f87-9e6d-5c4b3a2f1e08");
            MapUnlessExcluded<FileReceiptAsOfVersion0>("7b6a5948-3726-4154-8e3f-2a1b0c9d8e06");
            MapUnlessExcluded<ReceiptFiledAsOfVersion0>("2d3c4b5a-6978-4f6e-9d0c-1b2a3f4e5d07");
         }
         else
         {
            MapUnlessExcluded<Receipt>("5e4d3c2b-1a09-4f87-9e6d-5c4b3a2f1e08");
            MapUnlessExcluded<FileReceipt>("7b6a5948-3726-4154-8e3f-2a1b0c9d8e06");
            MapUnlessExcluded<ReceiptFiled>("2d3c4b5a-6978-4f6e-9d0c-1b2a3f4e5d07");
         }

         void MapUnlessExcluded<TType>(string typeId)
         {
            if(!build.ExcludedTypes.Contains(typeof(TType))) map.Map<TType>(typeId);
         }
      }
   }

   internal sealed class BuildMappingContext(int version, IReadOnlyCollection<Type> excludedTypes)
   {
      internal int Version { get; } = version;
      internal IReadOnlyCollection<Type> ExcludedTypes { get; } = excludedTypes;
   }
}
