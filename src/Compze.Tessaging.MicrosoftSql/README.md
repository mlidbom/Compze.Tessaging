# Compze.Tessaging.MicrosoftSql

Stores the inbox, the outbox and the known peers of [Compze.Tessaging](https://www.nuget.org/packages/Compze.Tessaging)'s exactly-once endpoints in a
SQL Server database.

In the environment of your endpoints, declare the domain database with `MsSqlDomainDatabase(...)`, from `Compze.Sql.MicrosoftSql`. Then call
`MsSqlTessagingSqlLayer()`, which adds each endpoint's tables to that database:

```csharp
using Compze.Sql.MicrosoftSql.Wiring;
using Compze.Tessaging.MicrosoftSql.Wiring;

endpointBuilder.ConfigurePersistence(registrar => registrar.MsSqlDomainDatabase("Accounts", connectionString)
                                                           .MsSqlTessagingSqlLayer());
```

See [The environment](https://compze.net/docs/tessaging/endpoints.html#the-environment) on compze.net.

Developed in [mlidbom/Compze.Tessaging](https://github.com/mlidbom/Compze.Tessaging), which releases it together with
Compze's other packages for tessaging and hosting, all at one version.
