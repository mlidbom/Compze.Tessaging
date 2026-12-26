# Compze.Hosting.Testing

This package provides `CloneAndBuild()`, an extension method for the dependency injection container of a test. It builds a new container from the
clone registrations of a root container.

## Using pooled databases

Reference `Compze.Sql.PostgreSql.Testing` and the package for the dependency injection container that the application uses. With Microsoft's
container, a test can do this:

```csharp
using Compze.DependencyInjection.Abstractions;
using Compze.DependencyInjection.Microsoft;
using Compze.Sql.PostgreSql.Testing;
using Compze.Sql.PostgreSql.Wiring;

IContainerBuilder builder = new MicrosoftContainerBuilder();
builder.Registrar.PgSqlTestDatabases(TimeSpan.FromMinutes(30));
using var root = builder.Build();

var hub = root.CreateCloneContainerBuilder();
hub.Registrar.PgSqlDomainDatabase("Hub");
using var container = hub.Build();
```

Select the database pool before you declare any named domain database on the same root. Otherwise, the registration throws an exception. The
declaration of the database is the same as in production, but uses the root's reserved test database for `Hub`. Dispose the root after its clones. For
other databases, use the corresponding packages, such as `Compze.Sql.MicrosoftSql.Testing`, with `MsSqlTestDatabases()` and `MySqlTestDatabases()`.

To test endpoints, use `TestingEndpointHost` in `Compze.Tessaging.Hosting.Testing`, with the transport, serializers and database of your choice.

## Installation

```shell
dotnet add package Compze.Hosting.Testing
```

## Source and releases

Developed in [mlidbom/Compze.Tessaging](https://github.com/mlidbom/Compze.Tessaging), which releases it together with
Compze's other packages for tessaging and hosting, all at one version.

## License

Apache-2.0
