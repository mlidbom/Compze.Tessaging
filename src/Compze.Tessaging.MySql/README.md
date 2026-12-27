# Compze.Tessaging.MySql

Stores the inbox, the outbox and the known peers of [Compze.Tessaging](https://www.nuget.org/packages/Compze.Tessaging)'s exactly-once endpoints in a
MySQL database.

In the environment of your endpoints, declare the domain database with `MySqlDomainDatabase(...)`, from `Compze.Sql.MySql`. Then call
`MySqlTessagingSqlLayer()`, which adds each endpoint's tables to that database:

```csharp
using Compze.Sql.MySql.Wiring;
using Compze.Tessaging.MySql.Wiring;

endpointBuilder.ConfigurePersistence(registrar => registrar.MySqlDomainDatabase("Accounts", connectionString)
                                                           .MySqlTessagingSqlLayer());
```

See [The environment](https://compze.net/docs/tessaging/endpoints.html#the-environment) on compze.net.

Developed in [mlidbom/Compze.Tessaging](https://github.com/mlidbom/Compze.Tessaging), which releases it together with
Compze's other packages for tessaging and hosting, all at one version.
