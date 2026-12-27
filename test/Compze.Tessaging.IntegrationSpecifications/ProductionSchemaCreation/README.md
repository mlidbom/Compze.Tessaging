# Specifications of production's schema creation

In production, the code that uses a domain database also creates its schema. This happens when an endpoint starts, or when a
container uses the database for the first time. Each SQL layer creates its own tables, while a lock in the database is held. The
names of an exactly-once endpoint's tables begin with the endpoint's name. The specifications cover four cases:

- **Several endpoints create their schemas in one database at the same time:**
  `ProductionSchemaCreation.Given_exactly_once_endpoints_joining_one_empty_domain_database_at_once`.
- **An endpoint starts again on a database that already contains its tables, with rows in them:**
  `ProductionSchemaCreation.Given_two_exactly_once_endpoints_restarted_on_their_domain_databases`.
- **An endpoint starts on a database from an earlier version of Compze, and adds the tables that are missing.** Its other tables already
  contain rows:
  `ProductionSchemaCreation.Given_an_exactly_once_endpoint_restarted_on_a_domain_database_with_the_tables_of_0_111_0_alpha`.
- **Two endpoints have names of the maximum length,** which are part of the names of their tables and indexes:
  `ProductionSchemaCreation.Given_two_exactly_once_endpoints_whose_names_are_at_the_28_character_cap`.

Some other specifications create schemas in the same way, such as
`SharedDomainDatabases.Given_two_exactly_once_endpoints_joined_to_one_domain_database`, whose endpoints join one database from hosts that are
started at different times.

By default, the database pool of a specification creates the schemas when it reserves the databases, and Tessaging's tables have
numbered names, such as `E1_InboxTessages`, instead of the names of their endpoints. The specifications here register their pools with
`TestDatabaseSchemas.CreatedByUsers`. The code that uses the databases then creates the schemas, and the tables are named after their
endpoints, as in production. A specification of schema creation that doesn't do this would pass without testing it.
