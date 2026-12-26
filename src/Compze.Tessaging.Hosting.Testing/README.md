# Compze.Tessaging.Hosting.Testing

`TestingEndpointHost` hosts your production endpoint declarations in a test. Each host has a private registry through which its endpoints discover each other, and tracks the tessages in flight. When you dispose the host, it throws each failure in the background that the test didn't await. The containers of its endpoints are clones of a shared root container.

## Host an exactly-once endpoint

This example uses Microsoft's dependency injection container, PostgreSQL and named pipes. In addition to this package, it needs `Compze.DependencyInjection.Microsoft`, `Compze.Sql.PostgreSql.Testing` and `Compze.Tessaging.PostgreSql`.

```csharp
var builder = new MicrosoftContainerBuilder();
builder.Registrar.PgSqlTestDatabases();

await using var host = TestingEndpointHost.Create(
   builder, registrar => registrar.NamedPipeEndpointTransport(),
   TestingEndpointHost.UseDatabasePerEndpointId(PgSqlDomainDatabaseRegistrar.PgSqlDomainDatabase,
                                            PgSqlTessagingRegistrar.PgSqlTessagingSqlLayer));
var backend = host.RegisterEndpoint(new BackendEndpointDeclaration());
await host.StartAsync();
```

- **Databases:** select the database pool on the root before you declare any named database. The database declaration is the same as in production, but gets its connection strings from the pool. `UseDatabasePerEndpointId` gives each endpoint its own database, which is reserved by the endpoint's id. An endpoint that restarts gets the same database, with its data, for as long as the root exists. If endpoints must share a database, pass your own `configureDomainDatabase`.
- **A host without `configureDomainDatabase`** declares no database. Each exactly-once endpoint must then be registered in an environment that declares one in its `ConfigureDomainDatabase`, such as a decorator of the host's `Environment`. Otherwise, registering the endpoint throws an exception that names the missing declaration.
- **SQL layers:** add the SQL layer of each persistence feature that the declaration uses. A best-effort endpoint needs only its transport.
- **The root container:** if you pass a container builder, the host builds the root and owns it. To use the same root and databases in several hosts, one after the other, pass a container that you have built, and dispose it after the last host.
- **Discovery:** to wait until the host's endpoints have discovered each other, call `AwaitEndpointsHaveDiscoveredEachOtherAsync()` after the start.
- **Disposal:** disposing the host waits until no tessages are in flight, and throws background failures. If a test intentionally leaves work in flight, use `DisposeWithoutAwaitingTessagesInFlightAsync()`.

## Register only the components a test needs

Building an endpoint fails if its container can't supply the dependencies of one of its handlers. If a test of one part of a large endpoint registers only the components of that part, turn this check off in the endpoint's declaration or environment. The endpoint still has all its handlers:

```csharp
endpointBuilder.AllowHandlersWithMissingDependencies();
```

A container without an endpoint makes the same check the first time that its `LocalTessagingEngine` is used. The engine's builder has the same method:

```csharp
builder.Registrar.LocalTessagingEngine(engine =>
{
   engine.AllowHandlersWithMissingDependencies();
   AccountHandlers.Declare(engine);
});
```

A handler with a missing dependency fails when it runs. Such a test doesn't detect a component that the application forgot to register. So write another test that composes the application as in production.

## Check that something did not happen

If there is a specific outcome to await, await it, because this makes a stronger test. Sometimes there is none, such as when you check that the handler of an offline ordering partition never ran. In that case, send the tommand, wait until no tessages are in flight, check the number of handling attempts, and then bring the partition online again in the same host.

```csharp
await host.AwaitNoTessagesInFlightAsync();
```

`TestingEndpointHost.AwaitNoTessagesInFlightAsync` waits until no tessage is in flight in any endpoint of the host. This includes delivery, handling and queued observations of tevents. The host continues to run. If the timeout expires, by default after 10 seconds, the method throws an exception that describes the remaining work.

- **A best-effort tevent** is in flight in the publisher's host until the subscriber acknowledges it, which it does after handling it, or until it is dropped. In the subscriber's host, it is in flight from its arrival until it has been handled or dropped, even if the connection ends meanwhile. If one host runs both endpoints, it waits for both.
- **A tessage in an offline ordering partition** isn't in flight. It is again when the partition is online.
- **A tessage that waits for its next handling attempt** is in flight. The exceptions are an unordered tommand of a nontransactional handler, and a scheduled tevent. They are in flight again when they are due.
- **The result is only valid while nothing else publishes tessages or puts work in flight again.**

## Await the failure a test expects

If an endpoint has marked a tessage failed, disposing the host throws that failure again. If a test expects the handling of a tessage to fail, it awaits the failure. This verifies the failure, and prevents the host from throwing it:

```csharp
await sender.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new ShipOrderTommand(orderId));

var failure = await host.AwaitHandlingFailureAsync<ShipOrderTommand>();
//failure.Endpoint is the id of the endpoint that marked the tommand failed. failure.Exception is the exception that the handling failed with.
```

- **An endpoint marks a tessage failed when its retry policy gives up.** So the wait includes all handling attempts that the policy allows. Use a policy that gives up soon, such as `RetryPolicy.GiveUpAfter(TimeSpan.Zero)`.
- **The type matches as for a subscription.** An interface matches every tessage type that implements it. An exactly-once tevent is matched by its own type, whatever its publisher wrapper.
- **Each failure is returned once, the earliest first.** A failure that occurred before the call is returned immediately. If a test expects several failures, it awaits each one.
- **If there is no such failure within the timeout,** which is 30 seconds by default, the method throws a `TimeoutException`. It lists the failures that nothing has awaited, and the tessages that are still being retried.

## Await the fatal stop a test expects

An endpoint stops immediately if it has a fatal failure itself, such as a tevent that it can't deserialize. Its `Stopped` task then faults with the failure. Disposing the host throws each such failure, so a test fails if one of its endpoints stops unexpectedly. If a test expects an endpoint to stop in this way, it awaits the stop. This returns the failure, and prevents the host from throwing it:

```csharp
var fatalStop = await host.AwaitFatalStopAsync(subscriber);
//fatalStop is the exception that the subscriber's Stopped task faulted with.
```

- **Only a stop that was started by the endpoint's own fatal failure counts.** If disposal or a call to `StopAsync` started the stop, that call throws the failures of the stop, and `AwaitFatalStopAsync` throws an `InvalidOperationException` when the endpoint has stopped.
- **If the endpoint hasn't stopped within the timeout,** which is 30 seconds by default, the method throws a `TimeoutException`.

## Give an endpoint the discovery its production composition gives it

Every endpoint that you register in the host's `Environment` uses the host's private registry, and an endpoint can discover others through only one registry. If an endpoint must use the same discovery as in production, such as another application's registry, use `EnvironmentWithoutEndpointRegistry`. It provides the tracking of tessages in flight, the transport and the domain database, like `Environment`, but not the host's registry. Write a decorator that adds the endpoint's discovery, and register the endpoint in it:

```csharp
sealed class BackOfficeDiscoveryEnvironment(IEndpointEnvironment hostEnvironment, IEndpointRegistry backOfficeRegistry) : IEndpointEnvironment
{
   readonly IEndpointEnvironment _hostEnvironment = hostEnvironment;
   readonly IEndpointRegistry _backOfficeRegistry = backOfficeRegistry;

   public void Configure(EndpointBuilder endpointBuilder)
   {
      _hostEnvironment.Configure(endpointBuilder);
      endpointBuilder.DiscoverEndpointsThrough(_backOfficeRegistry);
   }

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) => _hostEnvironment.ConfigureDomainDatabase(endpointBuilder);
}

var frontend = host.RegisterEndpoint(new FrontendEndpointDeclaration(),
                                     new BackOfficeDiscoveryEnvironment(host.EnvironmentWithoutEndpointRegistry, backOfficeRegistry));
```

Such an endpoint and the host's other endpoints don't discover each other. `AwaitEndpointsHaveDiscoveredEachOtherAsync()` awaits only the endpoints in the host's registry, and ignores this one.

To test a client that hosts no endpoint, build a `TypermediaClient` with `TypermediaClient.Build`. It has its own container, a client transport (`NamedPipeEndpointTransportClient()` or `TcpEndpointTransportClient()`), its own type mappings, and a registry that lists the endpoints that it calls. For a single endpoint, use `IEndpointRegistry.FromAddresses(endpoint.Address!)`. See [Calling endpoints from a pure Typermedia client in a test](Typermedia/README.md).

## Stand in for an endpoint whose connections fail

To test what a client does when its connection to an endpoint fails, pass it the address of an `IConnectionFailingEndpoint`. This listens like an endpoint with the chosen transport, but serves nothing. Every connection to it fails, in the way that you specify with a `ConnectionFailure`.

```csharp
await using var endpoint = IConnectionFailingEndpoint.StartListeningOnNamedPipe(
   ConnectionFailure.ImmediateDisconnect,
   onClientConnected: () => serverProcess.Kill(entireProcessTree: true));

//Pass endpoint.Address to the client under test, like the address of any endpoint.
```

To listen on TCP, use `StartListeningOnTcp(IPAddress.Loopback, ...)`.

- **`ConnectionFailure.ImmediateDisconnect`** closes each connection immediately after the client has opened it, before the client can send anything. This is what happens when an endpoint's process ends. The client gets a `TessageNotExecutedException`, because nothing that it requested was done.
- **`onClientConnected`** is optional. It runs for each client that connects, before the connection fails. Use it, for example, to end the process that the client would otherwise have reached.
- **Disposing the endpoint** stops it, and throws the failures that have occurred, such as an exception from `onClientConnected`.

Only Compze can add new kinds of `ConnectionFailure`.

## Where a host stores its files

A host stores its files, such as its endpoint registry, in a directory of the test process: `Compze/Tests/<process id>` in the temp folder. The test process deletes this directory when it exits. If the process crashes or is killed, the directory remains.

- **A file that is still open when the process exits can't be deleted on Windows.** An example is a file of a host that was never disposed. The process deletes the other files, and writes the names of the remaining ones to standard error, which VSTest includes in the TRX file of the test run.
- **A process that the test process starts uses the same directory.** It inherits it through the environment variable `COMPZE_TEST_PROCESS_DIRECTORY`. Its own testing hosts store their files there, and it leaves the deletion to the test process.

The tommand runner locks of the endpoints are stored elsewhere, in `Compze/Tests/TommandRunners` in the temp folder. All test processes on the machine share this folder. So if a test process is killed, such as when you stop a debugger, the next test process can take over its endpoints. The files of a lock are deleted when the lock is released. Files from a killed test process are deleted when another process takes its first lock.

The host stores the locks of all its endpoints there, whatever their environment and database declaration, unless an endpoint specifies its own folder with `ExactlyOnceEndpointBuilder.StoreTommandRunnerLocksIn`. It never uses `Compze/TommandRunners` in the local application data folder of the account that runs the tests, where the account's production endpoints store their locks.

## Installation

```shell
dotnet add package Compze.Tessaging.Hosting.Testing
```

## Source and releases

Developed in [mlidbom/Compze.Tessaging](https://github.com/mlidbom/Compze.Tessaging), which releases it together with
Compze's other packages for tessaging and hosting, all at one version.

## License

Apache-2.0
