using Compze.Internals.UnitOfWork;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading.Tasks;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine._private;

sealed partial class LocalTessagingEngine : ILocalTessagingEngine, IDisposable
{
   internal static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(Singleton.For<ContainerEngineAccessor>().CreatedBy(() => new ContainerEngineAccessor()),
                         Singleton.For<LocalTessagingEngine>().CreatedBy((TessageHandlerMap handlerMap, IScopeFactory scopeFactory, IBackgroundExceptionReporter backgroundExceptionReporter, ITessagesInFlightTracker tessagesInFlightTracker, ITaskRunner taskRunner, FatalFailures fatalFailures, ContainerEngineAccessor engineAccessor, TimeProvider clock)
                                                                            => new LocalTessagingEngine(handlerMap, scopeFactory, backgroundExceptionReporter, tessagesInFlightTracker, taskRunner, fatalFailures, engineAccessor, clock)),
                         Singleton.For<UnitOfWorkAdmission>().CreatedBy((LocalTessagingEngine engine) => engine.Admission),
                         Singleton.For<TeventObservationDispatcher>().CreatedBy((LocalTessagingEngine engine) => engine.ObservationDispatcher));

   LocalTessagingEngine(TessageHandlerMap handlerMap, IScopeFactory scopeFactory, IBackgroundExceptionReporter backgroundExceptionReporter, ITessagesInFlightTracker tessagesInFlightTracker, ITaskRunner taskRunner, FatalFailures fatalFailures, ContainerEngineAccessor engineAccessor, TimeProvider clock)
   {
      _fatalFailures = fatalFailures;
      _clock = clock;
      Admission = new UnitOfWorkAdmission();
      ObservationDispatcher = new TeventObservationDispatcher(handlerMap, scopeFactory, backgroundExceptionReporter, tessagesInFlightTracker, taskRunner, AssertDynamicObserverSubscriptionCovered);
      StopOnFatalFailureTask = StopOnFirstFatalFailureAsync();
      engineAccessor.SetEngine(this);
   }

   internal UnitOfWorkAdmission Admission { get; }

   internal TeventObservationDispatcher ObservationDispatcher { get; }

   public Task Stopped
   {
      get
      {
         //review-naming: ILocalTessagingEngine.Stopped, as IEndpoint.Stopped, whose own review-naming comment names Completion, as in
         //   TPL Dataflow and channels, as the other candidate (one-lifecycle-for-the-tessaging-engine, 2026-12-09).
         return _stopped.Task;
      }
   }

   public async Task StopAsync(CancellationToken cancellationToken = default)
   {
      AssertStopAllowed(UnitOfWorkId.Current, $"{nameof(ILocalTessagingEngine)}.{nameof(ILocalTessagingEngine.StopAsync)}", "the engine");
      await StartOrJoinStopAsync(StopTrigger.ExplicitStop, cancellationToken).caf();
   }

   public async Task AwaitNoTessagesInFlightAsync(CancellationToken cancellationToken = default)
   {
      await ObservationDispatcher.DrainAsync(cancellationToken: cancellationToken).caf();
      //A failed queue may have dropped observations even when no tessages remain in flight.
      if(_fatalFailures.FirstReported.IsCompleted) await Stopped.caf();
   }

   internal void AssertStopAllowed(UnitOfWorkId? unitOfWork, string stopCaller, string stopTarget) =>
      State.Assert(!Admission.HasAdmitted(unitOfWork),
                   $"{stopCaller} was called in a unit of work that has published or sent through {stopTarget}, so it could never complete: it waits for every such unit of work to commit or roll back, and this one can't end until the stop has. Call it once the unit of work has ended.");

   void AssertDynamicObserverSubscriptionCovered(TeventObserverRegistration observer) => _endpointLifecycle?.AssertDynamicObserverSubscriptionCovered(observer);

   Task CloseUnitOfWorkAdmissionAsync(Action<IReadOnlyList<string>> reportPendingUnitsOfWork, UnitOfWorkId? stopCallerUnitOfWork) =>
      Admission.CloseAsync(StopTargetDescription, reportPendingUnitsOfWork, stopCallerUnitOfWork);

   Task DrainAndStopObserversAsync(UnitOfWorkId? stopCallerUnitOfWork) => ObservationDispatcher.StopAsync(StopTargetDescription, stopCallerUnitOfWork);
}
