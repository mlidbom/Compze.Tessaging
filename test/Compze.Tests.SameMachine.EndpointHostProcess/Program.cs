using System.Diagnostics;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using System.Globalization;
using System.IO.Pipes;
using System.Net;
using System.Runtime.Loader;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.DependencyInjection.Microsoft;
using Compze.Hosting;
using Compze.Hosting.AcrossMachines;
using Compze.Internals.Logging;
using Compze.Hosting.SameMachine;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Typermedia;
using Compze.DbPool;
using Compze.Sql.MicrosoftSql.Testing;
using Compze.Sql.MicrosoftSql.Wiring;
using Compze.Sql.MySql.Testing;
using Compze.Sql.MySql.Wiring;
using Compze.Sql.PostgreSql.Testing;
using Compze.Sql.PostgreSql.Wiring;
using Compze.Tessaging.MicrosoftSql.Wiring;
using Compze.Tessaging.MySql.Wiring;
using Compze.Tessaging.PostgreSql.Wiring;
using Compze.Tessaging.Transport.NamedPipes;
using Compze.Tessaging.Transport.Tcp;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tests.SameMachine.EndpointHostProcess;

public static class Program
{
   public const string ExternalWorkComposition = "OutsideWork";

   public const string SharedReservationVariable = "COMPZE_SPECIFICATION_SHARED_RESERVATION";

   public const string SharedReservationSqlLayerVariable = "COMPZE_SPECIFICATION_SHARED_RESERVATION_SQL_LAYER";

   public const string ConnectionSettingsVariable = "COMPZE_SPECIFICATION_CONNECTION_SETTINGS";

   public const string ExactlyOnceDelayedAnnouncementComposition = "ExactlyOnceWithDelayedAnnouncement";

   public const string ExactlyOnceTessagingComposition = "ExactlyOnceTessaging";

   public const string DatabaselessComposition = "Databaseless";

   public const string StopOnRequestComposition = "StoppedWhenTold";

   public const string HandOverToSuccessorCommand = "hand-over-to-a-successor-within ";

   public const string StopWithoutSuccessorCommand = "stop-without-a-successor";

   public const string BestEffortPublisherComposition = "BestEffortPublisher";

   public const string Publish = "publish ";

   public const string Published = "published ";

   public const string SpecificationEndpointDiscovered = "Met the specification's endpoint";

   public const string NamedPipesTransport = "NamedPipes";

   public const string TcpTransport = "Tcp";

   public const string RegistryServerMode = "registry-server";

   public const string RegistryServerAddressFileName = "registry-server-address";

   public const string RegistryServerFailure = "The registry server stopped on a failure: ";

   public const string EnableAcceptRestriction = "can-be-forbidden-to-accept";

   public const string DisableAcceptCommand = "forbid-accepting";

   public const string AcceptDisabled = "Accepting forbidden";

   public const string ExternalWorkerStarted = "Outside worker started";

   public const string EndpointStartedAt = "The endpoint started at ";

   public const string EndpointFailure = "The endpoint stopped on a failure: ";

   public const string TestingHostProcessMode = "test-process-with-a-testing-host";

   public const string SkipHostDisposal = "leaving-the-testing-host-undisposed";

   public const string UseEndpointDatabase = "hosting-an-endpoint-that-binds-its-own-database";

   public const string TestingHostCreated = "The testing host is made";

   public static async Task<int> Main(string[] args)
   {
      try { return await RunAsync(args); }
      catch(AggregateException exception)
      {
         await Console.Error.WriteLineAsync(exception.ToString());
         return 1;
      }
   }

   static async Task<int> RunAsync(string[] args)
   {
      EnableNCrunchDependencyResolution();

      //The parent captures console output. Include delivery attempts, failures and backoff in its diagnostics.
      CompzeLogger.LogLevel = LogLevel.Debug;

      if(args is [TestingHostProcessMode, .. var testingHostOptions])
         return await RunTestingHostProcessAsync(skipDisposal: testingHostOptions.Contains(SkipHostDisposal),
                                                                  useEndpointDatabase: testingHostOptions.Contains(UseEndpointDatabase));

      if(args is [RegistryServerMode, var serverWorkDirectory, var parentProcessId, .. var options])
         return await ServeRegistryUntilSpecificationExitAsync(new DirectoryInfo(serverWorkDirectory),
                                                                          int.Parse(parentProcessId, CultureInfo.InvariantCulture),
                                                                          enableAcceptRestriction: options is [EnableAcceptRestriction]);

      var registryName = args[0];
      var workDirectory = new DirectoryInfo(args[1]); //Holds the registry's backing file.
      var specificationProcessId = int.Parse(args[2], CultureInfo.InvariantCulture);
      var composition = args[3];
      var configureTransport = GetTransportConfiguration(args[4]);

      using var registry = InterprocessEndpointRegistry.OpenOrCreate(registryName, workDirectory);
      //The pool of the shared database is registered in a root container that outlives the endpoint, as the documentation of the
      //test databases' packages requires. An exactly-once endpoint releases its process lock after its container has been
      //disposed, on a database session that the pool opened.
      var rootBuilder = new MicrosoftContainerBuilder();
      if(composition is ExactlyOnceTessagingComposition or ExactlyOnceDelayedAnnouncementComposition or ExternalWorkComposition) SharedDatabase.JoinPool(rootBuilder.Registrar);
      await using IDependencyInjectionContainer root = rootBuilder.Build();
      var host = EndpointHost.Production.Create(() => root.CreateCloneContainerBuilder());
      await using(host)
      {
         var delayAnnouncement = composition == ExactlyOnceDelayedAnnouncementComposition;
         var exactlyOnceEnvironment = new ExactlyOnceTessagingEnvironment(configureTransport,
                                                                         delayAnnouncement ? it => it.DiscoverEndpointsThrough(registry) : it => it.ParticipateIn(registry));
         Endpoint endpoint = composition switch
         {
            ExactlyOnceTessagingComposition or ExactlyOnceDelayedAnnouncementComposition => host.RegisterEndpoint(new ExactlyOnceTessagingEndpointDeclaration(), exactlyOnceEnvironment),
            ExternalWorkComposition => host.RegisterEndpoint(new ExternalWorkEndpoint(workDirectory), exactlyOnceEnvironment),
            DatabaselessComposition or StopOnRequestComposition => host.RegisterEndpoint(new DatabaselessEndpointDeclaration(), new DatabaselessEnvironment(registry, configureTransport)),
            BestEffortPublisherComposition => host.RegisterEndpoint(new BestEffortPublisherDeclaration(), new DiscoveringEnvironment(registry, configureTransport)),
            _ => throw new ArgumentOutOfRangeException(nameof(args), composition, $"Unknown composition argument. Pass {ExactlyOnceTessagingComposition}, {ExactlyOnceDelayedAnnouncementComposition}, {ExternalWorkComposition}, {DatabaselessComposition}, {StopOnRequestComposition} or {BestEffortPublisherComposition}.")
         };

         await host.StartAsync();
         await Console.Out.WriteLineAsync(EndpointStartedAt + endpoint.Address._assert().NotNull().Uri);
         using var announcement = delayAnnouncement
                                     ? await EndpointHostProcessAnnouncement.PublishWhenRequestedAsync(registry, workDirectory, endpoint.Address._assert().NotNull())
                                     : null;

         //This process ends when the specification process does, whether that exits or is killed. So a crashed test run leaves no
         //endpoint host process behind.
         using var specificationProcess = Process.GetProcessById(specificationProcessId);
         if(composition == BestEffortPublisherComposition) await PublishOnRequestAsync(endpoint);
         else if(composition == StopOnRequestComposition) await StopOnRequestAsync(endpoint);
         else if(composition != ExternalWorkComposition) await RunUntilSpecificationExitAsync(endpoint, specificationProcess);
         else
         {
            await Console.Out.WriteLineAsync(ExternalWorkerStarted);
            //The application can keep running after its endpoint has reported a fatal stop, while the stop still waits for a
            //handler.
            Task? stopTask = null;
            while(await Console.In.ReadLineAsync() == "begin-stop") stopTask ??= endpoint.StopAsync();
            if(stopTask != null) await stopTask;
         }
      }

      return 0;
   }

   static async Task<int> RunTestingHostProcessAsync(bool skipDisposal, bool useEndpointDatabase)
   {
      var rootBuilder = new MicrosoftContainerBuilder();
      if(useEndpointDatabase) SharedDatabase.JoinPool(rootBuilder.Registrar);
      await using var host = TestingEndpointHost.Create(rootBuilder, registrar => registrar.TcpEndpointTransport(listenAddress: IPAddress.Loopback));
      await Console.Out.WriteLineAsync(TestingHostCreated);
      if(useEndpointDatabase)
      {
         var endpoint = host.RegisterEndpoint(new TommandRunnerEndpoint(), new SharedDatabaseEnvironment(host.Environment));
         await host.StartAsync();
         await Console.Out.WriteLineAsync(EndpointStartedAt + endpoint.Address._assert().NotNull().Uri);
      }
      while(await Console.In.ReadLineAsync() != null) {}
      if(skipDisposal) Environment.Exit(0);
      return 0;
   }

   static async Task StopOnRequestAsync(Endpoint endpoint)
   {
      var line = await Console.In.ReadLineAsync() ?? throw new InvalidOperationException("The specification ended this process's standard input without saying how to stop its endpoint.");
      if(line.StartsWith(HandOverToSuccessorCommand, StringComparison.Ordinal))
         await endpoint.HandOverToSuccessorAsync(TimeSpan.FromMilliseconds(int.Parse(line[HandOverToSuccessorCommand.Length..], CultureInfo.InvariantCulture)));
      else if(line == StopWithoutSuccessorCommand)
         await endpoint.StopAsync();
      else
         throw new InvalidOperationException($"Expected {HandOverToSuccessorCommand}<milliseconds> or {StopWithoutSuccessorCommand}, not {line}.");
   }

   static async Task RunUntilSpecificationExitAsync(Endpoint endpoint, Process specificationProcess)
   {
      var specificationExit = specificationProcess.WaitForExitAsync();
      await Task.WhenAny(specificationExit, endpoint.Stopped);
      if(endpoint.Stopped.Exception is {} failure)
         await Console.Out.WriteLineAsync(EndpointFailure + string.Join(" | ", failure.Flatten().InnerExceptions.Select(it => it.Message.ReplaceLineEndings(" "))));
      await specificationExit;
   }

   static async Task PublishOnRequestAsync(Endpoint endpoint)
   {
      using var discoveryCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(60));
      await endpoint.AwaitReadinessAsync(ReadinessTypes.From(typeof(SpecificationReadinessTuery)), discoveryCancellation.Token);
      await Console.Out.WriteLineAsync(SpecificationEndpointDiscovered);
      while(await Console.In.ReadLineAsync() is {} line)
      {
         if(!line.StartsWith(Publish, StringComparison.Ordinal)) throw new InvalidOperationException($"Expected a line starting with {Publish}, not {line}.");
         var number = int.Parse(line[Publish.Length..], CultureInfo.InvariantCulture);
         await endpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new NumberedHostProcessTevent(number));
         await Console.Out.WriteLineAsync(Published + number.ToString(CultureInfo.InvariantCulture));
      }
   }

   static async Task<int> ServeRegistryUntilSpecificationExitAsync(DirectoryInfo workDirectory, int specificationProcessId, bool enableAcceptRestriction)
   {
      using var specificationProcess = Process.GetProcessById(specificationProcessId);
      var specificationExit = specificationProcess.WaitForExitAsync();
      var server = EndpointRegistryServer.StartListeningAt(new IPEndPoint(IPAddress.Loopback, port: 0));
      //Written to a file with another name, which is then renamed, so that the specification never reads an incomplete file.
      var temporaryAddressFile = Path.Combine(workDirectory.FullName, RegistryServerAddressFileName + ".being-written");
      await File.WriteAllTextAsync(temporaryAddressFile, server.Address.ToString());
      File.Move(temporaryAddressFile, Path.Combine(workDirectory.FullName, RegistryServerAddressFileName));

      if(enableAcceptRestriction) await DisableAcceptOnRequestAsync();
      await Task.WhenAny(server.Stopped, specificationExit);
      if(server.Stopped.Exception is {} failure)
      {
         await Console.Out.WriteLineAsync(RegistryServerFailure + failure.InnerException?.GetType().FullName);
         await Console.Error.WriteLineAsync(failure.ToString());
         await specificationExit;
         return 0; //The server has already stopped, and disposing it would throw its failure again.
      }

      await specificationExit;
      await server.DisposeAsync();
      return 0;
   }

   static async Task DisableAcceptOnRequestAsync()
   {
      var request = await Console.In.ReadLineAsync();
      if(request != DisableAcceptCommand) throw new InvalidOperationException($"Expected the line {DisableAcceptCommand} on standard input, not {request ?? "its end"}.");
      if(!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Only on Linux can this process forbid itself to accept connections.");
      ConnectionAcceptanceFilter.DisableAccept();
      await Console.Out.WriteLineAsync(AcceptDisabled);
   }

   class ExactlyOnceTessagingEndpointDeclaration : ExactlyOnceEndpointDeclaration<EndpointHostProcessEndpointIdentity>
   {
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappedTypesFromAssemblyContaining<HostProcessTommand>();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand(async (HostProcessTommand _, IUnitOfWorkTommandSender unitOfWorkTommandSender) =>
                        await unitOfWorkTommandSender.SendAsync(new SpecificationReplyTommand()))
         .ForTommand((ScheduleDeadline schedule, IUnitOfWorkTeventPublisher publisher) => publisher.PublishAtAsync(schedule.Deadline, DateTime.UnixEpoch));

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => handle
         .ForTevent<IDeadlineTevent.Elapsed>(AwaitPublicationPermissionAsync);

      static async Task AwaitPublicationPermissionAsync(IDeadlineTevent.Elapsed deadline)
      {
         using var pipe = new NamedPipeClientStream(".", ((ScheduledDeadline)deadline).PublicationGateName, PipeDirection.In, PipeOptions.Asynchronous);
         using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
         await pipe.ConnectAsync(timeout.Token);
         await pipe.ReadExactlyAsync(new byte[1], timeout.Token);
      }
   }

   sealed class ExternalWorkEndpoint(DirectoryInfo workDirectory) : ExactlyOnceTessagingEndpointDeclaration
   {
      readonly DirectoryInfo _workDirectory = workDirectory;
      protected override void RegisterNonTransactionalAtLeastOnceTommandHandlers(INonTransactionalAtLeastOnceTommandHandlerRegistrar registrar) =>
         registrar.ForTommand<ExternalStepTommand, ITommandHandlingAttempt>(GetReceipt, new TommandExecutionPolicy<ExternalStepTommand>
         {
            HandlingAttemptTimeout = TimeSpan.FromMinutes(2),
            MaximumConcurrentHandlingAttempts = 1,
            RetryPolicy = RetryPolicy.GiveUpAfter(TimeSpan.Zero)
         });

      TommandHandlerResult GetReceipt(ExternalStepTommand step, ITommandHandlingAttempt attempt)
      {
         //The external resource is shared by the old worker and its replacement. Overlap fails the handling attempt.
         using var externalResource = new FileStream(Path.Combine(_workDirectory.FullName, $"{step.Id}.external"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
         using var pipe = new NamedPipeClientStream(".", step.ReceiptPipe, PipeDirection.InOut);
         pipe.Connect(30_000);
         using var writer = new BinaryWriter(pipe, System.Text.Encoding.UTF8, leaveOpen: true);
         writer.Write(attempt.Id.Number);
         writer.Write(attempt.PreviousAttemptWithoutOutcome?.Number ?? 0);
         writer.Flush();
         using var cancellationRegistration = attempt.CancellationToken.Register(() =>
            File.WriteAllText(Path.Combine(_workDirectory.FullName, $"{step.Id}.stopping"), "cancelled"));
         //The external host can store a receipt for this stable request even if this process dies here.
         if(pipe.ReadByte() != 1) throw new IOException("The external host did not confirm the step.");
         return new TommandHandlerResult(new SpecificationReplyTommand());
      }
   }

   sealed class TommandRunnerEndpoint : ExactlyOnceEndpointDeclaration<EndpointHostProcessEndpointIdentity>
   {
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappedTypesFromAssemblyContaining<HostProcessTommand>();

      protected override void RegisterNonTransactionalAtLeastOnceTommandHandlers(INonTransactionalAtLeastOnceTommandHandlerRegistrar registrar) =>
         registrar.ForTommand<ExternalStepTommand, ITommandHandlingAttempt>((_, _) => new TommandHandlerResult(), new TommandExecutionPolicy<ExternalStepTommand>
         {
            HandlingAttemptTimeout = TimeSpan.FromMinutes(1),
            MaximumConcurrentHandlingAttempts = 1,
            RetryPolicy = RetryPolicy.GiveUpAfter(TimeSpan.Zero)
         });
   }

   sealed class SharedDatabaseEnvironment : IEndpointEnvironment
   {
      readonly IEndpointEnvironment _hostEnvironment;

      internal SharedDatabaseEnvironment(IEndpointEnvironment hostEnvironment) => _hostEnvironment = hostEnvironment;

      public void Configure(EndpointBuilder endpointBuilder)
      {
         _hostEnvironment.Configure(endpointBuilder);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder)
      {
         _hostEnvironment.ConfigureDomainDatabase(endpointBuilder);
         endpointBuilder.ConfigurePersistence(registrar => SharedDatabase.DeclareDomainDatabase(registrar));
      }
   }

   static class SharedDatabase
   {
      const string Name = "shared-database";
      static SharedReservation Reservation => SharedReservation.Parse(Environment.GetEnvironmentVariable(SharedReservationVariable)._assert().NotNull());
      static string? SqlLayer => Environment.GetEnvironmentVariable(SharedReservationSqlLayerVariable);
      static string ConnectionSettings => Environment.GetEnvironmentVariable(ConnectionSettingsVariable) ?? "";

      internal static IComponentRegistrar JoinPool(IComponentRegistrar rootRegistrar) => SqlLayer switch
      {
         "MsSql" => rootRegistrar.MsSqlTestDatabaseSharedByAnotherProcess(Name, Reservation, it => it.ConnectionString = ConnectionSettings),
         "PgSql" => rootRegistrar.PgSqlTestDatabaseSharedByAnotherProcess(Name, Reservation, it => it.ConnectionString = ConnectionSettings),
         "MySql" => rootRegistrar.MySqlTestDatabaseSharedByAnotherProcess(Name, Reservation, it => it.ConnectionString = ConnectionSettings),
         _ => throw UnknownSqlLayer()
      };

      internal static IComponentRegistrar DeclareDomainDatabase(IComponentRegistrar registrar) => SqlLayer switch
      {
         "MsSql" => registrar.MsSqlDomainDatabase(Name).MsSqlTessagingSqlLayer(),
         "PgSql" => registrar.PgSqlDomainDatabase(Name).PgSqlTessagingSqlLayer(),
         "MySql" => registrar.MySqlDomainDatabase(Name).MySqlTessagingSqlLayer(),
         _ => throw UnknownSqlLayer()
      };

      static ArgumentOutOfRangeException UnknownSqlLayer() =>
         new(SharedReservationSqlLayerVariable, SqlLayer, $"Unknown sql layer in {SharedReservationSqlLayerVariable}. Pass MsSql, PgSql or MySql.");
   }

   class DatabaselessEndpointDeclaration : BestEffortEndpointDeclaration<EndpointHostProcessEndpointIdentity>
   {
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappedTypesFromAssemblyContaining<HostProcessTommand>();

      protected override IReadOnlyList<EndpointId> RequiredPeers => [SpecificationProcessEndpointIdentity.Id];

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle
         .ForTevent((ISpecificationProcessTevent.Published _, IUnitOfWorkTeventPublisher teventPublisher) =>
                       teventPublisher.Publish(new HostProcessReplyTevent()));

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
         .ForTuery((HostEndpointIdentityTuery _) => new ResponderIdentity(responderName: EndpointHostProcessEndpointIdentity.Name))
         .ForTuery((RespondingProcessTuery _) => new ResponderIdentity(responderName: CurrentProcessIdentity))
         .ForTuery((ProcessKillingTuery tuery) =>
         {
            if(tuery.ProcessToKill == Environment.ProcessId) Process.GetCurrentProcess().Kill();
            return new ResponderIdentity(responderName: CurrentProcessIdentity);
         })
         .ForTuery(async (NonRespondingHostTuery _, IRemoteTypermediaCall call) =>
         {
            await Task.Delay(Timeout.InfiniteTimeSpan, call.CancellationToken);
            return new ResponderIdentity(responderName: EndpointHostProcessEndpointIdentity.Name);
         });

      protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) => handle
         .ForTommand((HostProcessResultTommand _) => new HostProcessTommandResult(executedBy: EndpointHostProcessEndpointIdentity.Name))
         .ForTommand((HostProcessVoidTommand _) => {});
   }

   public static string FormatProcessIdentity(int processId) => $"process {processId.ToString(CultureInfo.InvariantCulture)}";

   static string CurrentProcessIdentity => FormatProcessIdentity(Environment.ProcessId);

   class BestEffortPublisherDeclaration : BestEffortEndpointDeclaration<EndpointHostProcessEndpointIdentity>
   {
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappedTypesFromAssemblyContaining<HostProcessTommand>();
      protected override IReadOnlyList<EndpointId> RequiredPeers => [SpecificationProcessEndpointIdentity.Id];
   }

   static Action<EndpointBuilder> GetTransportConfiguration(string transport) => transport switch
   {
      NamedPipesTransport => endpointBuilder => endpointBuilder.NamedPipeEndpointTransport(),
      TcpTransport => endpointBuilder => endpointBuilder.TcpEndpointTransport(listenAddress: IPAddress.Loopback),
      _ => throw new ArgumentOutOfRangeException(nameof(transport), transport, $"Unknown transport argument. Pass {NamedPipesTransport} or {TcpTransport}.")
   };

   class ExactlyOnceTessagingEnvironment : IEndpointEnvironment
   {
      readonly Action<EndpointBuilder> _declareDiscovery;
      readonly Action<EndpointBuilder> _configureTransport;

      internal ExactlyOnceTessagingEnvironment(Action<EndpointBuilder> configureTransport, Action<EndpointBuilder> declareDiscovery)
      {
         _declareDiscovery = declareDiscovery;
         _configureTransport = configureTransport;
      }

      public void Configure(EndpointBuilder endpointBuilder)
      {
         _configureTransport(endpointBuilder);
         _declareDiscovery(endpointBuilder);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
         endpointBuilder.ConfigurePersistence(registrar => SharedDatabase.DeclareDomainDatabase(registrar));
   }

   class DatabaselessEnvironment : IEndpointEnvironment
   {
      readonly InterprocessEndpointRegistry _registry;
      readonly Action<EndpointBuilder> _configureTransport;

      internal DatabaselessEnvironment(InterprocessEndpointRegistry registry, Action<EndpointBuilder> configureTransport)
      {
         _registry = registry;
         _configureTransport = configureTransport;
      }

      public void Configure(EndpointBuilder endpointBuilder)
      {
         _configureTransport(endpointBuilder);
         endpointBuilder.ParticipateIn(_registry);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) {}
   }

   class DiscoveringEnvironment : IEndpointEnvironment
   {
      readonly InterprocessEndpointRegistry _registry;
      readonly Action<EndpointBuilder> _configureTransport;

      internal DiscoveringEnvironment(InterprocessEndpointRegistry registry, Action<EndpointBuilder> configureTransport)
      {
         _registry = registry;
         _configureTransport = configureTransport;
      }

      public void Configure(EndpointBuilder endpointBuilder)
      {
         _configureTransport(endpointBuilder);
         endpointBuilder.DiscoverEndpointsThrough(_registry);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) {}
   }

   public const string NCrunchRuntimeAssemblyDirectoryVariableName = "COMPZE_NCRUNCH_RUNTIME_ASSEMBLY_DIRECTORY";

   static void EnableNCrunchDependencyResolution()
   {
      var nCrunchRuntimeAssemblyDirectory = Environment.GetEnvironmentVariable(NCrunchRuntimeAssemblyDirectoryVariableName);
      if(nCrunchRuntimeAssemblyDirectory == null) return;
      AssemblyLoadContext.Default.Resolving += (loadContext, assemblyName) =>
      {
         var candidate = Path.Combine(nCrunchRuntimeAssemblyDirectory, assemblyName.Name + ".dll");
         return File.Exists(candidate) ? loadContext.LoadFromAssemblyPath(candidate) : null;
      };
   }
}
