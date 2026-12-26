using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.SerializedData;
using Compze.Sql.Testing;
using Compze.Tessaging.SerializedDataMigrations.Specifications.StoredTypes;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.SerializedDataMigrations.Specifications.TestInfrastructure;

public abstract class ApplicationDomainDatabase : UniversalTestBase
{
   internal const string DatabaseName = "Office";

   readonly IDependencyInjectionContainer _root;
   readonly List<IDependencyInjectionContainer> _migrationPrograms = [];

   protected ApplicationDomainDatabase()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      //The builds declare different contents for the database, and use it one after another. So the pool leaves the creation of
      //the schema to them, as in production.
      builder.Registrar.RegisterMatrixDbPoolIfNeeded(TestDatabaseSchemas.CreatedByUsers);
      _root = builder.Build();
   }

   protected IContainerBuilder CreateContainerBuilder(int version, ITypeMap? typeMap = null)
   {
      var builder = _root.CreateCloneContainerBuilder();
      builder.Registrar.Register(Singleton.For<ITypeMap>().Instance(typeMap ?? ApplicationBuilds.CreateTypeMap(version)));
      if(version == 0) builder.Registrar.OverrideSerializedDataVersionOfAssemblyContaining<Receipt>(version: 0);
      return builder;
   }

   protected ISerializedDataMigrator CreateMigrator(ITypeMap? typeMap = null)
   {
      var builder = CreateContainerBuilder(ApplicationBuilds.Version1, typeMap);
      builder.Registrar.RegisterMatrixEndpointPersistence(DatabaseName);
      var program = builder.Build();
      _migrationPrograms.Add(program);
      return program.RootResolver.Resolve<ISerializedDataMigrator>();
   }

   protected static async Task<InvalidOperationException?> GetRejectionAsync(Func<Task> migrate)
   {
      try
      {
         await migrate();
         return null;
      }
      catch(InvalidOperationException rejection)
      {
         return rejection;
      }
   }

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var program in _migrationPrograms) await program.DisposeAsync();
      await _root.DisposeAsync();
   }
}
