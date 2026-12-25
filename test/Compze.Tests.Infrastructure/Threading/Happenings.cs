using System.Collections.Immutable;
using Compze.Threading;

namespace Compze.Tests.Infrastructure.Threading;

public sealed class Happenings(TimeSpan timeout)
{
   readonly TimeSpan _timeout = timeout;
   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly List<string> _happened = [];

   public void Add(string happening) => _monitor.Update(() => _happened.Add(happening));

   public ImmutableArray<string> SoFar => _monitor.Read(() => _happened.ToImmutableArray());

   public async Task AwaitAsync(string happening, int times = 1)
   {
      if(!await _monitor.TryAwaitAsync(() => _happened.Count(it => it == happening) >= times, waitTimeout: new WaitTimeout(_timeout)))
         throw new TimeoutException($"Waited {_timeout} for '{happening}' to happen {times} time(s). What happened: {string.Join(", ", SoFar)}");
   }

   public async Task WaitForPossibleOccurrenceAsync(string happening, TimeSpan time) =>
      await _monitor.TryAwaitAsync(() => _happened.Contains(happening), waitTimeout: new WaitTimeout(time));
}
