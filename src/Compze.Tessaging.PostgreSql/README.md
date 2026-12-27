# Compze.Tessaging.PostgreSql

Stores the inbox, the outbox and the known peers of [Compze.Tessaging](https://www.nuget.org/packages/Compze.Tessaging)'s exactly-once endpoints in a
PostgreSQL database.

In the environment of your endpoints, declare the domain database with `PgSqlDomainDatabase(...)`, from `Compze.Sql.PostgreSql`. Then call
`PgSqlTessagingSqlLayer()`, which adds each endpoint's tables to that database:

```csharp
using Compze.Sql.PostgreSql.Wiring;
using Compze.Tessaging.PostgreSql.Wiring;

endpointBuilder.ConfigurePersistence(registrar => registrar.PgSqlDomainDatabase("Accounts", connectionString)
                                                           .PgSqlTessagingSqlLayer());
```

See [The environment](https://compze.net/docs/tessaging/endpoints.html#the-environment) on compze.net.

Developed in [mlidbom/Compze.Tessaging](https://github.com/mlidbom/Compze.Tessaging), which releases it together with
Compze's other packages for tessaging and hosting, all at one version.
