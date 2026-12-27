using System.Collections.Concurrent;
using System.Diagnostics;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Clock;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.Underscore;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public abstract class ExactlyOnceSenderAndReceiverSpecification : UniversalTestBase
{
   static readonly WaitTimeout GateTimeout = WaitTimeout.Seconds(30);

   readonly RetryPolicy? _receiverRetryPolicy;
   readonly RunningFakeTimeProvider? _endpointClock;
   readonly IDependencyInjectionContainer _rootContainer;
   readonly ConcurrentQueue<HandlingAttempt> _handlingAttempts = new();
   readonly ConcurrentQueue<HandledTommand> _handled = new();
   readonly ConcurrentQueue<int> _observedTeventNumbers = new();
   readonly ConcurrentQueue<int> _handledTeventNumbers = new();
   readonly ConcurrentQueue<HandlingAttempt> _cancelledHandlingAttempts = new();
   readonly ConcurrentDictionary<int, TessageId> _sentTommandIds = new();
   readonly ConcurrentQueue<IAdministrationTevent> _administrationTevents = new();
   readonly ConcurrentQueue<ITessageHandlingAttemptFailed<NumberedExactlyOnceTommand>> _failedTommandHandlingAttempts = new();
   readonly ConcurrentQueue<ITessageMarkedFailed<IExactlyOnceTommand>> _exactlyOnceTommandFailureMarks = new();
   TestingEndpointHost? _host;

   protected IThreadGate HandlingAttemptsGate { get; } = IThreadGate.NewOpen(GateTimeout, nameof(HandlingAttemptsGate));

   protected IThreadGate HandledGate { get; } = IThreadGate.NewOpen(GateTimeout, nameof(HandledGate));

   protected IThreadGate HandledTeventsGate { get; } = IThreadGate.NewOpen(GateTimeout, nameof(HandledTeventsGate));

   protected IThreadGate AdministrationTeventsGate { get; } = IThreadGate.NewOpen(GateTimeout, nameof(AdministrationTeventsGate));

   protected int FirstTommandFailureCount { get; set; }

   protected bool FailFirstAdministrationObservation { get; set; }

   protected bool WaitForFirstTommandAttemptCancellation { get; set; }

   protected ExactlyOnceSenderAndReceiverSpecification(RetryPolicy? receiverRetryPolicy, RunningFakeTimeProvider? endpointClock = null)
   {
      _receiverRetryPolicy = receiverRetryPolicy;
      _endpointClock = endpointClock;
      _rootContainer = TestEnv.DIContainer.CreateTestingContainerBuilder()
                              ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded())
                              .Build();
   }

   protected IReadOnlyList<HandlingAttempt> HandlingAttempts => [.. _handlingAttempts];
   protected IReadOnlyList<int> HandledTommandNumbers => [.. _handled.Select(it => it.Number)];
   protected IReadOnlyList<int> ObservedTeventNumbers => [.. _observedTeventNumbers];
   protected IReadOnlyList<int> HandledTeventNumbers => [.. _handledTeventNumbers];
   protected HandledTommand GetHandledTommand(int tommandNumber) => _handled.Single(it => it.Number == tommandNumber);
   protected IReadOnlyList<HandlingAttempt> GetTommandHandlingAttempts(int tommandNumber) => [.. _handlingAttempts.Where(it => it.TommandNumber == tommandNumber)];

   protected IReadOnlyList<IAdministrationTevent> ObservedAdministrationTevents => [.. _administrationTevents];

   protected IReadOnlyList<string> ObservedAdministrationTeventKinds =>
      [.._administrationTevents.Select(it => it switch
      {
         ITessageHandlingAttemptFailed => nameof(ITessageHandlingAttemptFailed),
         ITessageMarkedFailed => nameof(ITessageMarkedFailed),
         _ => it.GetType().Name
      })];

   protected IReadOnlyList<ITessageHandlingAttemptFailed<NumberedExactlyOnceTommand>> ObservedFailedTommandHandlingAttempts => [.. _failedTommandHandlingAttempts];

   protected IReadOnlyList<ITessageMarkedFailed<IExactlyOnceTommand>> ObservedTommandFailureMarks => [.. _exactlyOnceTommandFailureMarks];

   protected IReadOnlyList<int> CancelledTommandNumbers => [.. _cancelledHandlingAttempts.Select(it => it.TommandNumber)];

   protected RunningFakeTimeProvider EndpointClock => _endpointClock._assert().NotNull();

   protected ExactlyOnceEndpoint Sender { get; private set; } = null!;
   protected ExactlyOnceEndpoint Receiver { get; set; } = null!;

   protected static EndpointId SenderId => SenderDeclaration.Id;
   protected static EndpointId ReceiverId => ReceiverDeclaration.Id;

   protected ITessagingAdministration SenderAdministration => Sender.ServiceLocator.Resolve<ITessagingAdministration>();
   protected ITessagingAdministration ReceiverAdministration => Receiver.ServiceLocator.Resolve<ITessagingAdministration>();

   protected static async Task<FailedTessagesPage> GetFailedTessagesAsync(ITessagingAdministration administration) =>
      await administration.Navigator.GetAsync(EndpointAdministration.FailedTessages);

   protected async Task StartHostAsync()
   {
      var host = BuildHost();
      await host.StartAsync();
      await host.AwaitEndpointsHaveDiscoveredEachOtherAsync();
   }

   protected TestingEndpointHost BuildHost()
   {
      _host = MatrixEndpointHost.Create(_rootContainer);
      Sender = _host.RegisterEndpoint(new SenderDeclaration(_endpointClock));
      Receiver = _host.RegisterEndpoint(new ReceiverDeclaration(this));
      return _host;
   }

   protected async Task AwaitReceiverStoppingAsync(WaitTimeout timeout)
   {
      var waitStartedAt = Stopwatch.GetTimestamp();
      while(Receiver.IsRunning)
      {
         if(Stopwatch.GetElapsedTime(waitStartedAt) > timeout) throw new TimeoutException($"The Receiver was still running {timeout} after the wait for its stop began.");
         await Task.Delay(TimeSpan.FromMilliseconds(1));
      }
   }

   protected async Task AwaitReceiverStopOrConditionAsync(Func<bool> condition, TimeSpan timeout)
   {
      var deadline = DateTime.UtcNow + timeout;
      while(!Receiver.Stopped.IsCompleted && !condition() && DateTime.UtcNow < deadline)
         await Task.Delay(TimeSpan.FromMilliseconds(10));
   }

   protected IReadOnlyList<string> ReceiverFailureMessages =>
      [.. Receiver.Stopped.Exception?.Flatten().InnerExceptions.SelectMany(EnumerateExceptionChain).Select(it => it.Message) ?? []];

   static IEnumerable<Exception> EnumerateExceptionChain(Exception exception)
   {
      for(var current = exception; current != null; current = current.InnerException) yield return current;
   }

   protected async Task StopReceiverAsync(CancellationToken cancellationToken) => await Receiver.StopAsync(cancellationToken);

   protected void Send(int tommandNumber)
   {
      var tommand = new NumberedExactlyOnceTommand(tommandNumber);
      _sentTommandIds[tommandNumber] = tommand.Id;
      Sender.ServiceLocator.Resolve<IIndependentTommandSender>().Send(tommand);
   }

   protected async Task SendAsync(int tommandNumber) => await SendAsync(new NumberedExactlyOnceTommand(tommandNumber));

   protected async Task SendAsync(NumberedExactlyOnceTommand tommand)
   {
      _sentTommandIds[tommand.Number] = tommand.Id;
      await Sender.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(tommand);
   }

   protected async Task SendInUnitOfWorkAsync(params int[] tommandNumbers) =>
      await Sender.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         foreach(var tommandNumber in tommandNumbers)
         {
            var tommand = new NumberedExactlyOnceTommand(tommandNumber);
            _sentTommandIds[tommandNumber] = tommand.Id;
            await unitOfWork.Resolve<IUnitOfWorkTommandSender>().SendAsync(tommand);
         }
      });

   protected TessageId GetTommandId(int tommandNumber) => _sentTommandIds[tommandNumber];

   protected DbPool.IReservedDatabase ReceiverDatabase => Receiver.ServiceLocator.Resolve<DbPool.IDbPool>().GetDatabase(ReceiverId.ToString());

   protected DbPool.IReservedDatabase SenderDatabase => Sender.ServiceLocator.Resolve<DbPool.IDbPool>().GetDatabase(SenderId.ToString());

   protected async Task<FailedTessageResource> FailFirstTommandAsync()
   {
      FirstTommandFailureCount = 1;
      await SendAsync(1);
      await SendAsync(2);
      await HandledGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
      return (await GetFailedTessagesAsync(ReceiverAdministration)).FailedTessages.Single();
   }

   protected void PublishInUnitOfWork(params NumberedExactlyOnceTevent[] tevents) =>
      Sender.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
      {
         foreach(var tevent in tevents) unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(tevent);
      });

   protected async Task PublishInUnitOfWorkAsync(params NumberedExactlyOnceTevent[] tevents) =>
      await Sender.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         foreach(var tevent in tevents) await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(tevent);
      });

   protected async Task<AggregateException?> DisposeHostAsync() => await CaptureHostDisposalExceptionAsync(host => host.DisposeAsync().AsTask());

   protected async Task<AggregateException?> DisposeHostWithoutAwaitingTessagesInFlightAsync() =>
      await CaptureHostDisposalExceptionAsync(host => host.DisposeWithoutAwaitingTessagesInFlightAsync());

   async Task<AggregateException?> CaptureHostDisposalExceptionAsync(Func<TestingEndpointHost, Task> dispose)
   {
      var host = _host!;
      _host = null;
      try
      {
         await dispose(host);
         return null;
      }
      catch(AggregateException exception)
      {
         return exception;
      }
   }

   protected async Task<string> GetTommandFailureMessageAsync() =>
      (await _host!.AwaitHandlingFailureAsync<NumberedExactlyOnceTommand>()).Exception.Message;

   protected Task<AggregateException> AwaitFatalReceiverStopAsync(TimeSpan timeout) => _host!.AwaitFatalStopAsync(Receiver, timeout);

   protected static IReadOnlyList<int> GetFailedTommandNumbers(AggregateException? hostDisposalException) =>
      hostDisposalException is null
         ? []
         : [.. hostDisposalException.Flatten().InnerExceptions.OfType<IntentionalHandlerFailureException>().Select(it => it.TommandNumber)];

   protected override async Task DisposeAsyncInternal()
   {
      try
      {
         if(_host != null) await _host.DisposeAsync();
         await _rootContainer.DisposeAsync();
      }
      finally
      {
         _endpointClock?.Dispose();
      }
   }

   async Task HandleAsync(NumberedExactlyOnceTommand tommand, CancellationToken cancellationToken)
   {
      //The Receiver handles one exactly-once tessage at a time, so no other handling attempt runs while this one counts.
      var attemptNumber = _handlingAttempts.Count(it => it.TommandNumber == tommand.Number) + 1;
      var handlingAttempt = new HandlingAttempt(tommand.Number, attemptNumber);
      _handlingAttempts.Enqueue(handlingAttempt);
      await HandlingAttemptsGate.AwaitPassThroughAsync(CancellationToken.None);

      if(tommand.Number == 1 && attemptNumber == 1 && WaitForFirstTommandAttemptCancellation)
         await AwaitCancellationAsync(handlingAttempt, cancellationToken);

      if(tommand.Number == 1 && attemptNumber <= FirstTommandFailureCount) throw new IntentionalHandlerFailureException(tommand.Number, attemptNumber);

      _handled.Enqueue(new HandledTommand(tommand.Number));
      await HandledGate.AwaitPassThroughAsync(CancellationToken.None);
   }

   async Task HandleTeventAsync(INumberTevent.Published tevent)
   {
      _handledTeventNumbers.Enqueue(tevent.Number);
      await HandledTeventsGate.AwaitPassThroughAsync(CancellationToken.None);
   }

   async Task ObserveAdministrationTeventAsync(IAdministrationTevent tevent)
   {
      //The observer gets one tevent at a time, so no other call changes the count during this one.
      _administrationTevents.Enqueue(tevent);
      await AdministrationTeventsGate.AwaitPassThroughAsync();
      if(FailFirstAdministrationObservation && _administrationTevents.Count == 1) throw new IntentionalAdministrationObserverFailureException();
   }

   async Task AwaitCancellationAsync(HandlingAttempt handlingAttempt, CancellationToken cancellationToken)
   {
      try
      {
         await Task.Delay(TimeSpan.FromMinutes(1), cancellationToken);
      }
      catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested)
      {
         _cancelledHandlingAttempts.Enqueue(handlingAttempt);
         throw;
      }
      throw new TimeoutException($"The token passed to handling attempt {handlingAttempt.AttemptNumber} of tommand {handlingAttempt.TommandNumber} was not cancelled within a minute.");
   }

   protected class HandlingAttempt(int tommandNumber, int attemptNumber)
   {
      public int TommandNumber { get; } = tommandNumber;
      public int AttemptNumber { get; } = attemptNumber;
      public long StartedAt { get; } = Stopwatch.GetTimestamp();
   }

   protected class HandledTommand(int number)
   {
      public int Number { get; } = number;
      public long HandledAt { get; } = Stopwatch.GetTimestamp();
   }

   class SenderDeclaration : ExactlyOnceEndpointDeclaration<SenderDeclaration>, IEndpointIdentity
   {
      public static string Name => "Sender";
      public static EndpointId Id => new(Guid.Parse("3F6B9E21-7C40-4D85-A1E3-92B5C07D4E18"));

      readonly TimeProvider? _clock;
      internal SenderDeclaration(TimeProvider? clock) => _clock = clock;

      protected override void Declare(ExactlyOnceEndpointBuilder endpoint)
      {
         if(_clock is {} clock) endpoint.Registrar.Register(Singleton.For<TimeProvider>().Instance(clock));
      }

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();
   }

   class ReceiverDeclaration : ExactlyOnceEndpointDeclaration<ReceiverDeclaration>, IEndpointIdentity
   {
      public static string Name => "Receiver";
      public static EndpointId Id => new(Guid.Parse("A8D24F57-1B93-4E06-8C7A-5D31E9F02B64"));

      readonly ExactlyOnceSenderAndReceiverSpecification _specification;
      internal ReceiverDeclaration(ExactlyOnceSenderAndReceiverSpecification specification) => _specification = specification;

      protected override RetryPolicy? RetryPolicy => _specification._receiverRetryPolicy;

      protected override void Declare(ExactlyOnceEndpointBuilder endpoint)
      {
         if(_specification._endpointClock is {} clock) endpoint.Registrar.Register(Singleton.For<TimeProvider>().Instance(clock));
      }

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((NumberedExactlyOnceTommand tommand, IUnitOfWorkResolver _, CancellationToken cancellationToken) => _specification.HandleAsync(tommand, cancellationToken));

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => handle
         .ForTevent((INumberTevent.Published tevent, IUnitOfWorkResolver _) => _specification.HandleTeventAsync(tevent));

      //Because of this observer, the inbox deserializes an arriving tevent when it registers it, to enqueue it for observation.
      protected override void ObserveTevents(ITeventObservationRegistrar observe) => observe
         .ForTevent((INumberTevent.Published tevent, IScopeResolver _) => _specification._observedTeventNumbers.Enqueue(tevent.Number));

      protected override void ObserveAdministrationTevents(IAdministrationTeventObservationRegistrar observe) => observe
         .ForTevent((IAdministrationTevent tevent, IScopeResolver _) => _specification.ObserveAdministrationTeventAsync(tevent))
         .ForTevent((ITessageHandlingAttemptFailed<NumberedExactlyOnceTommand> tevent, IScopeResolver _) =>
          {
             _specification._failedTommandHandlingAttempts.Enqueue(tevent);
             return Task.CompletedTask;
          })
         .ForTevent((ITessageMarkedFailed<IExactlyOnceTommand> tevent, IScopeResolver _) =>
          {
             _specification._exactlyOnceTommandFailureMarks.Enqueue(tevent);
             return Task.CompletedTask;
          });
   }
}
