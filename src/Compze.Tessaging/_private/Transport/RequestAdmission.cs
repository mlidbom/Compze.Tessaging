using Compze.Threading;

namespace Compze.Tessaging._private.Transport;

sealed class RequestAdmission
{
   readonly IAwaitableMonitor _state = IAwaitableMonitor.New();
   bool _closed;
   int _active;

   internal bool TryAdmit() => _state.Update(() =>
   {
      if(_closed) return false;
      _active++;
      return true;
   });

   internal void Close() => _state.Update(() => _closed = true);
   internal void OnExecutionFinished() => _state.Update(() => _active--);
   internal Task AwaitDrainedAsync() => _state.TryAwaitAsync(() => _active == 0);
}
