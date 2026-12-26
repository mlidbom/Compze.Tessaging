using System.IO.Pipes;
using Compze.Must;
using Compze.Tessaging.TessageBus.Exceptions;
using Compze.DependencyInjection;
using Compze.Tessaging.Endpoints;
using Compze.Hosting;
using Compze.Hosting.SameMachine;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tests.SameMachine.EndpointHostProcess;
using Compze.Threading;
using System.Collections.Concurrent;
using Compze.Tessaging;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Threading.Testing;
//The unqualified name Program silently resolves to the entry point xUnit v3 generates into THIS test assembly, not to the endpoint host process's class.
using EndpointHostProcessProgram = Compze.Tests.SameMachine.EndpointHostProcess.Program;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

using Compze.TypeIdentifiers.DependencyInjection;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.UnitOfWork;

namespace Compze.Tessaging.IntegrationSpecifications.SameMachine;

public partial class Given_a_separate_process_hosting_an_endpoint_discovered_through_a_shared_interprocess_registry : UniversalTestBase
{
   //The parent needs its database during startup, the 90-second outside-work scenario and shutdown.
   static readonly TimeSpan ParentDatabaseReservation = TimeSpan.FromMinutes(3);
   readonly TemporaryDirectory _workDirectory = new();
   readonly InterprocessEndpointRegistry _registry;
   readonly IDependencyInjectionContainer _root;
   readonly IEndpointHost _specificationHost;
   readonly ExactlyOnceEndpoint _specificationEndpoint;
   readonly ConcurrentQueue<TessageId> _publishedDeadlines = new();
   readonly TaskCompletionSource _deadlineHandled = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly IThreadGate _replyTommandGate = IThreadGate.NewOpen(WaitTimeout.Seconds(1), "replyTommand");

   public Given_a_separate_process_hosting_an_endpoint_discovered_through_a_shared_interprocess_registry()
   {

      var registryName = _workDirectory.Directory.Name;
      _registry = InterprocessEndpointRegistry.OpenOrCreate(registryName, _workDirectory.Directory);

      //The test databases are registered in a root container that outlives the endpoint, as the documentation of their packages
      //requires. The endpoint's process lock is released after its container has been disposed, on a database session that the
      //pool opened.
      _root = TestEnv.DIContainer.CreateTestingContainerBuilder()._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded(ParentDatabaseReservation)).Build();
      _specificationHost = EndpointHost.Production.Create(() => _root.CreateCloneContainerBuilder(), new SharedRegistryEnvironment(_registry));
      _specificationEndpoint = _specificationHost.RegisterEndpoint(new SpecificationEndpointDeclaration(this));
   }

   class SharedRegistryEnvironment : IEndpointEnvironment
   {
      readonly InterprocessEndpointRegistry _registry;
      internal SharedRegistryEnvironment(InterprocessEndpointRegistry registry) => _registry = registry;

      public void Configure(EndpointBuilder endpointBuilder)
      {
         endpointBuilder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());
         endpointBuilder.ParticipateIn(_registry);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
         endpointBuilder.ConfigurePersistence(registrar => registrar.RegisterMatrixEndpointPersistence(connectionStringName: endpointBuilder.Configuration.Id.ToString()));
   }

   class SpecificationEndpointDeclaration : ExactlyOnceEndpointDeclaration<SpecificationEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "SpecificationEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("C143AAD9-E33C-4A8A-A594-E75A8A125DE0"));

      readonly Given_a_separate_process_hosting_an_endpoint_discovered_through_a_shared_interprocess_registry _specification;
      internal SpecificationEndpointDeclaration(Given_a_separate_process_hosting_an_endpoint_discovered_through_a_shared_interprocess_registry specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappedTypesFromAssemblyContaining<HostProcessTommand>();

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => handle
         .ForTevent((IDeadlineTevent.Elapsed deadline, IUnitOfWorkResolver scope) =>
            scope.OnCommittedSuccessfully(() =>
            {
               _specification._publishedDeadlines.Enqueue(deadline.Id);
               _specification._deadlineHandled.TrySetResult();
            }));

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((SpecificationReplyTommand _) => _specification._replyTommandGate.AwaitPassThroughAsync());
   }

   protected override Task InitializeAsyncInternal() => _specificationHost.StartAsync();

   Task<DbPool.SharedReservation> GetHostProcessDatabaseAsync() =>
      _root.RootResolver.Resolve<DbPool.IDbPool>().GetDatabase("endpoint host process").ShareReservationAsync();

   protected override async Task DisposeAsyncInternal()
   {
      try
      {
         await _specificationHost.DisposeAsync();
         await _root.DisposeAsync();
      }
      finally
      {
         _registry.Dispose();
         _workDirectory.Dispose();
      }
   }

   [PCT] public async Task an_interrupted_outside_step_recovers_on_its_original_lock_domain_and_a_clean_stop_allows_a_different_domain()
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
      var originalAccount = _workDirectory.Directory.CreateSubdirectory("original-account");
      var differentAccount = _workDirectory.Directory.CreateSubdirectory("different-account");
      var step = new ExternalStepTommand();
      var database = await GetHostProcessDatabaseAsync();
      using var receipt = new NamedPipeServerStream(step.ReceiptPipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
      await using(var firstWorker = StartWorker(originalAccount))
      {
         await firstWorker.AwaitExternalWorkerStartupAsync(timeout.Token);
         await _specificationEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(step);
         (await ReadHandlingAttemptAsync(receipt)).Must().Be((1, 0));
      } //Kill the worker before returning the receipt.
      receipt.Disconnect();

      await using(var rejectedWorker = StartWorker(differentAccount))
      {
         (await rejectedWorker.WaitForExitAsync(timeout.Token)).Must().Be(1);
         rejectedWorker.ConsoleOutput.Must().Contain("has not been closed normally on");
         rejectedWorker.ConsoleOutput.Must().Contain("with the original account and directory");
      }

      await using(var recoveredWorker = StartWorker(originalAccount))
      {
         await recoveredWorker.AwaitExternalWorkerStartupAsync(timeout.Token);
         (await ReadHandlingAttemptAsync(receipt)).Must().Be((2, 1));
         await receipt.WriteAsync(new byte[] { 1 }, timeout.Token);
         await _replyTommandGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(30));
         await recoveredWorker.StopExternalWorkerGracefullyAsync(timeout.Token);
      }

      await using var successorWorker = StartWorker(differentAccount);
      await successorWorker.AwaitExternalWorkerStartupAsync(timeout.Token);
      var nextStep = new ExternalStepTommand();
      using var nextReceipt = new NamedPipeServerStream(nextStep.ReceiptPipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
      await _specificationEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(nextStep);
      (await ReadHandlingAttemptAsync(nextReceipt)).Must().Be((1, 0));
      await nextReceipt.WriteAsync(new byte[] { 1 }, timeout.Token);
      await _replyTommandGate.AwaitPassedThroughCountEqualToAsync(2, timeout: WaitTimeout.Seconds(30));

      EndpointHostProcessHandle StartWorker(DirectoryInfo account) =>
         EndpointHostProcessHandle.Start(_workDirectory.Directory.Name, _workDirectory.Directory, EndpointHostProcessProgram.ExternalWorkComposition, account, database);

      async Task<(int Number, int Previous)> ReadHandlingAttemptAsync(NamedPipeServerStream pipe)
      {
         await pipe.WaitForConnectionAsync(timeout.Token);
         var attemptNumbers = new byte[sizeof(int) * 2];
         await pipe.ReadExactlyAsync(attemptNumbers, timeout.Token);
         return (BitConverter.ToInt32(attemptNumbers, 0), BitConverter.ToInt32(attemptNumbers, sizeof(int)));
      }
   }

   [PCT] public async Task a_publisher_killed_during_scheduled_publication_is_replaced_and_the_original_tevent_commits_once()
   {
      var deadline = new ScheduledDeadline();
      var database = await GetHostProcessDatabaseAsync();
      using var timeout = new CancellationTokenSource();
      using var gate = new NamedPipeServerStream(deadline.PublicationGateName, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
      await using(var permission = EndpointHostProcessAnnouncement.OpenPermissionPipe(_workDirectory.Directory))
      await using(var publisher = EndpointHostProcessHandle.Start(_workDirectory.Directory.Name, _workDirectory.Directory, EndpointHostProcessProgram.ExactlyOnceDelayedAnnouncementComposition, sharedDatabase: database))
      {
         await publisher.AwaitReadyToAnnounceAsync(permission);
         await permission.WriteAsync(new byte[] { 1 });
         //After this round trip, the child process has discovered the subscriber. The tevent is scheduled only then.
         await _specificationEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new HostProcessTommand());
         await _replyTommandGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(30));
         timeout.CancelAfter(TimeSpan.FromSeconds(60));
         await _specificationEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new ScheduleDeadline(deadline));
         await publisher.AwaitProcessSignalAsync(gate.WaitForConnectionAsync(timeout.Token), "enter the publication gate", timeout.Token);
      }
      gate.Disconnect();
      _publishedDeadlines.ToArray().Must().BeEmpty();

      await using var replacement = EndpointHostProcessHandle.Start(_workDirectory.Directory.Name, _workDirectory.Directory, EndpointHostProcessProgram.ExactlyOnceTessagingComposition, sharedDatabase: database);
      await replacement.AwaitProcessSignalAsync(gate.WaitForConnectionAsync(timeout.Token), "enter the publication gate as the replacement", timeout.Token);
      await gate.WriteAsync(new byte[] { 1 }, timeout.Token);
      await replacement.AwaitProcessSignalAsync(_deadlineHandled.Task.WaitAsync(timeout.Token), "deliver the published deadline to the specification", timeout.Token);
      _publishedDeadlines.ToArray().Must().SequenceEqual([deadline.Id]);
   }

   [PCT] public async Task a_tommand_sent_to_the_process_is_handled_there_and_its_reply_tommand_comes_back()
   {
      await using var permission = EndpointHostProcessAnnouncement.OpenPermissionPipe(_workDirectory.Directory);
      await using var child = EndpointHostProcessHandle.Start(_workDirectory.Directory.Name, _workDirectory.Directory, EndpointHostProcessProgram.ExactlyOnceDelayedAnnouncementComposition,
                                                              sharedDatabase: await GetHostProcessDatabaseAsync());
      await child.AwaitReadyToAnnounceAsync(permission);
      //The child is listening and its database is ready. This send can bind only after the child announces to the shared registry.
      try
      {
         var sendTask = _specificationEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new HostProcessTommand());
         sendTask.IsCompletedSuccessfully.Must().BeFalse();
         await permission.WriteAsync(new byte[] { 1 });
         await sendTask;
      }
      catch(NoHandlerForTessageTypeException discoveryTimeout)
      {
         child.ThrowIfProcessExited();
         throw new InvalidOperationException($"The endpoint host process was not discovered within the endpoint's handler-availability timeout.{Environment.NewLine}{child.ConsoleOutput}", discoveryTimeout);
      }

      try
      {
         await _replyTommandGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(30));
      }
      catch(Exception replyWaitFailure)
      {
         child.ThrowIfProcessExited();
         //The send succeeded. The child process's console output contains its diagnostics about the handling of the tommand and
         //the delivery of the reply.
         throw new InvalidOperationException($"The reply tommand never arrived, and the endpoint host process is still running.{Environment.NewLine}{child.ConsoleOutput}", replyWaitFailure);
      }
   }
}
