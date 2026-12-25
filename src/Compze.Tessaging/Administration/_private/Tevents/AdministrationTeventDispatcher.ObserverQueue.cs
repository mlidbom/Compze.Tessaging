using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading;

namespace Compze.Tessaging.Administration._private.Tevents;

sealed partial class AdministrationTeventDispatcher
{
   sealed class ObserverQueue
   {
      readonly AdministrationTeventObserver _observer;
      readonly EndpointId _endpointId;
      readonly IScopeFactory _scopeFactory;
      readonly DroppingDispatchQueue<IAdministrationTevent> _queue;

      internal ObserverQueue(AdministrationTeventObserver observer, EndpointId endpointId, IScopeFactory scopeFactory, IBackgroundExceptionReporter backgroundExceptionReporter, ITaskRunner taskRunner, int capacity)
      {
         _observer = observer;
         _endpointId = endpointId;
         _scopeFactory = scopeFactory;
         _queue = new DroppingDispatchQueue<IAdministrationTevent>("Administration tevent observation", capacity, (tevent, _) => ObserveAsync(tevent), NotifyTeventsDroppedAsync, backgroundExceptionReporter, taskRunner);
      }

      internal bool CanObserve(IAdministrationTevent tevent) => _observer.CanObserve(tevent);

      internal bool TryEnqueue(IAdministrationTevent tevent, DateTime occurredUtc) => _queue.TryEnqueue(tevent, occurredUtc);

      internal Task AwaitDrainedAsync(WaitTimeout timeout) => _queue.AwaitDrainedAsync(timeout);

      async Task ObserveAsync(IAdministrationTevent tevent) =>
         await _scopeFactory.ExecuteInIsolatedScopeAsync(scope => _observer.ObserveAsync(tevent, scope)).caf();

      async Task NotifyTeventsDroppedAsync(DateTime earliestDroppedUtc)
      {
         var teventsDropped = new AdministrationTeventsDropped(_endpointId, earliestDroppedUtc);
         if(CanObserve(teventsDropped)) await ObserveAsync(teventsDropped).caf();
      }
   }
}
