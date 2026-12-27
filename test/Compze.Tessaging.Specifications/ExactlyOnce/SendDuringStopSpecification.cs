using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Specifications.AtLeastOnce;
using Compze.Tessaging.Specifications.TessageBus;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.Underscore;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public abstract class SendDuringStopSpecification : UniversalTestBase
{
   protected static readonly WaitTimeout TestTimeout = WaitTimeout.Seconds(30);

   readonly IDependencyInjectionContainer _rootContainer;
   readonly ConcurrentQueue<Exception> _handlerSendFailures = new();
   int _stepHandlingAttemptCount;
   int _outsideStepHandlingAttemptCount;
   TestingEndpointHost? _host;

   protected SendDuringStopSpecification() =>
      _rootContainer = TestEnv.DIContainer.CreateTestingContainerBuilder()
                              ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded())
                              .Build();

   IThreadGate SendingGate { get; } = IThreadGate.NewClosed(TestTimeout, nameof(SendingGate));

   private protected IReceivingEndpointDeclaration Receiver { get; } = new ReceiverDeclaration();
   private protected IReceivingEndpointDeclaration SecondReceiver { get; } = new SecondReceiverDeclaration();

   protected TestingEndpointHost Host => _host!;
   protected ExactlyOnceEndpoint Worker { get; private set; } = null!;

   protected IReadOnlyList<Exception> WaitingSendFailures { get; private set; } = [];

   protected IReadOnlyList<Exception> HandlerSendFailures => [.._handlerSendFailures];

   protected int StepHandlingAttemptCount => _stepHandlingAttemptCount;
   protected int OutsideStepHandlingAttemptCount => _outsideStepHandlingAttemptCount;

   private protected async Task RestartHostAsync(params IReadOnlyList<IReceivingEndpointDeclaration> receivers)
   {
      if(_host != null) await _host.DisposeWithoutAwaitingTessagesInFlightAsync();
      _host = MatrixEndpointHost.Create(_rootContainer);
      Worker = _host.RegisterEndpoint(new WorkerDeclaration(this));
      foreach(var receiver in receivers) _host.RegisterEndpoint(receiver);
      await _host.StartAsync();
      await _host.AwaitEndpointsHaveDiscoveredEachOtherAsync();
   }

   protected async Task SendFromWorkerAsync(int number) => await WorkerSender.SendAsync(new NumberedExactlyOnceTommand(number));

   protected async Task SendStepToWorkerAsync() => await WorkerSender.SendAsync(new DeferredStep(1));

   protected async Task SendOutsideStepToWorkerAsync() => await WorkerSender.SendAsync(new OutsideStep(1));

   IIndependentTommandSender WorkerSender => Worker.ServiceLocator.Resolve<IIndependentTommandSender>();

   protected async Task StopWorkerDuringHandlingAsync() => await EndWorkerDuringHandlingAsync(() => Worker.StopAsync());

   protected async Task HandOverWorkerDuringHandlingAsync()
   {
      var successor = Host.RegisterEndpoint(new WorkerDeclaration(this));
      await EndWorkerDuringHandlingAsync(() => successor.StartAsync());
      Worker = successor;
   }

   async Task EndWorkerDuringHandlingAsync(Func<Task> endWorker)
   {
      await SendingGate.AwaitQueueLengthEqualToAsync(1);
      var stoppingWorker = Worker;
      var sender = WorkerSender;
      Task[] waitingSends = [sender.SendAsync(new UnhandledTommand()), Task.Run(() => sender.Send(new UnhandledTommand()))];

      var endTask = endWorker();
      WaitingSendFailures = [await EndpointStop.GetInterruptedWaitFailureAsync(waitingSends[0]), await EndpointStop.GetInterruptedWaitFailureAsync(waitingSends[1])];
      await EndpointStop.AwaitDiscoveryStoppedAsync(stoppingWorker);
      SendingGate.Open();
      await endTask;
   }

   protected override async Task DisposeAsyncInternal()
   {
      SendingGate.Open();
      if(_host != null) await _host.DisposeWithoutAwaitingTessagesInFlightAsync(); //A step that the Worker has not handled when it stops remains in flight.
      await _rootContainer.DisposeAsync();
   }

   async Task HandleStepAsync(IUnitOfWorkResolver unitOfWork)
   {
      Interlocked.Increment(ref _stepHandlingAttemptCount);
      await SendTommandsAsync(unitOfWork);
   }

   TommandHandlerResult HandleOutsideStep()
   {
      Interlocked.Increment(ref _outsideStepHandlingAttemptCount);
      return new TommandHandlerResult(new NumberedExactlyOnceTevent(1));
   }

   async Task SendTommandsAsync(IUnitOfWorkResolver unitOfWork)
   {
      await SendingGate.AwaitPassThroughAsync();
      var sender = unitOfWork.Resolve<IUnitOfWorkTommandSender>();
      var asynchronousSend = sender.SendAsync(new NumberedExactlyOnceTommand(2));
      await asynchronousSend.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      var synchronousSend = Task.Run(() => sender.Send(new NumberedExactlyOnceTommand(3)));
      await synchronousSend.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

      foreach(var failure in new[] { asynchronousSend, synchronousSend }.Select(it => it.Exception?.InnerException).OfType<Exception>())
         _handlerSendFailures.Enqueue(failure);
      await Task.WhenAll(asynchronousSend, synchronousSend);
   }

   sealed class WorkerDeclaration(SendDuringStopSpecification specification) : ExactlyOnceEndpointDeclaration<WorkerDeclaration>, IEndpointIdentity
   {
      readonly SendDuringStopSpecification _specification = specification;

      public static string Name => "Worker";
      public static EndpointId Id { get; } = new(Guid.Parse("B1E0C2B5-7A55-4C0B-9F43-6C1B0E7C5D91"));

      protected override TimeSpan? HandlerAvailabilityTimeout => TimeSpan.FromHours(1);
      protected override RetryPolicy RetryPolicy => RetryPolicy.GiveUpAfter(TimeSpan.Zero);
      protected override void Declare(ExactlyOnceEndpointBuilder endpoint) => endpoint.EnableProcessHandover(TestTimeout);
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();

      protected override void RegisterDeferredTommandHandlers(IDeferredTommandHandlerRegistrar handle) => handle
         .ForTommand((DeferredStep _, IUnitOfWorkResolver unitOfWork) => _specification.HandleStepAsync(unitOfWork));

      protected override void RegisterNonTransactionalAtLeastOnceTommandHandlers(INonTransactionalAtLeastOnceTommandHandlerRegistrar handle) => handle
         .ForTommand(_ => _specification.HandleOutsideStep(), new TommandExecutionPolicy<OutsideStep>
          {
             HandlingAttemptTimeout = TimeSpan.FromMinutes(1), MaximumConcurrentHandlingAttempts = 1, RetryPolicy = RetryPolicy.GiveUpAfter(TimeSpan.Zero)
          });

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => handle
         .ForTevent((INumberTevent.Published _, IUnitOfWorkResolver unitOfWork) => _specification.SendTommandsAsync(unitOfWork));
   }

   private protected interface IReceivingEndpointDeclaration : IExactlyOnceEndpointDeclaration
   {
      IReadOnlyList<int> HandledNumbers { get; }

      Task AwaitHandledCountAsync(int count);
   }

   abstract class ReceivingEndpointDeclaration<TIdentity> : ExactlyOnceEndpointDeclaration<TIdentity>, IReceivingEndpointDeclaration where TIdentity : IEndpointIdentity
   {
      readonly ConcurrentQueue<int> _handledNumbers = new();
      readonly IThreadGate _handledGate = IThreadGate.NewOpen(TestTimeout, "HandledGate");

      public IReadOnlyList<int> HandledNumbers => [.._handledNumbers];
      public async Task AwaitHandledCountAsync(int count) => await _handledGate.AwaitPassedThroughCountEqualToAsync(count);

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((NumberedExactlyOnceTommand tommand, IUnitOfWorkResolver unitOfWork) => unitOfWork.OnCommittedSuccessfully(() =>
          {
             _handledNumbers.Enqueue(tommand.Number);
             _handledGate.AwaitPassThrough();
          }));
   }

   sealed class ReceiverDeclaration : ReceivingEndpointDeclaration<ReceiverDeclaration>, IEndpointIdentity
   {
      public static string Name => "Receiver";
      public static EndpointId Id { get; } = new(Guid.Parse("5F0A93D7-2C68-4E1D-8B7A-D3F45E19A602"));
   }

   sealed class SecondReceiverDeclaration : ReceivingEndpointDeclaration<SecondReceiverDeclaration>, IEndpointIdentity
   {
      public static string Name => "SecondReceiver";
      public static EndpointId Id { get; } = new(Guid.Parse("C84D1E6F-90B3-47A2-A5CE-7F2B6D08E135"));
   }
}
