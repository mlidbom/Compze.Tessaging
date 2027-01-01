using Compze.Threading;

namespace Compze.Tessaging._private.Transport;

sealed class RequestAdmission(TimeProvider clock)
{
   readonly TimeProvider _clock = clock;
   readonly IAwaitableMonitor _state = IAwaitableMonitor.New();
   readonly HashSet<ExecutingRequest> _executing = [];
   bool _closed;

   internal IReadOnlyCollection<ExecutingRequest> Executing => _state.Read(() => _executing.ToList());

   ///<summary>Returns null if the admission is closed.</summary>
   internal ExecutingRequest? TryAdmit(TransportRequest request)
   {
      var execution = new ExecutingRequest(request, _clock);
      return _state.Update(() => !_closed && _executing.Add(execution)) ? execution : null;
   }

   internal void Close() => _state.Update(() => _closed = true);
   internal void OnExecutionFinished(ExecutingRequest execution) => _state.Update(() => _executing.Remove(execution));
   internal Task AwaitDrainedAsync() => _state.TryAwaitAsync(() => _executing.Count == 0);
}
