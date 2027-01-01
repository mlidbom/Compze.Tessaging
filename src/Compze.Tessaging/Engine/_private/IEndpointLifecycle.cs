using Compze.Tessaging.Engine.HandlerRegistration._private;

namespace Compze.Tessaging.Engine._private;

interface IEndpointLifecycle
{
   string StopTargetDescription { get; }

   string FatalStopSummary { get; }

   void OnStopRequested();

   Task RunStopPhasesAsync(LocalTessagingEngine.StopOperation stop, Func<Action<IReadOnlyList<string>>, Task> runEngineStopPhasesAsync);

   Task HandOverAsync(Action<string> reportStopPhase);

   void OnFinalJoinTimeout();

   string DescribeExecutingRequests();

   string DescribeRetainedResources(IReadOnlyList<Exception> fatalFailures);

   void AssertDynamicObserverSubscriptionCovered(TeventObserverRegistration observer);
}
