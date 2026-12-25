using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public class NamedDomainDatabaseEnvironment(IEndpointEnvironment environment, string databaseName, Action<IComponentRegistrar>? registerFurtherSqlLayers = null) : IEndpointEnvironment
{
   readonly IEndpointEnvironment _environment = environment;
   readonly string _databaseName = databaseName;
   readonly Action<IComponentRegistrar>? _registerFurtherSqlLayers = registerFurtherSqlLayers;

   public void Configure(EndpointBuilder endpointBuilder) => _environment.Configure(endpointBuilder);

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
      endpointBuilder.ConfigurePersistence(registrar =>
      {
         registrar.RegisterMatrixEndpointPersistence(connectionStringName: _databaseName);
         _registerFurtherSqlLayers?.Invoke(registrar);
      });
}
