using System.Collections.Immutable;
using Compze.Threading;

namespace Compze.Tests.Infrastructure.Threading;

public sealed class OccurrenceRecorder(TimeSpan timeout)
{
   readonly TimeSpan _timeout = timeout;
   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly List<string> _occurrences = [];

   public void Record(string occurrence) => _monitor.Update(() => _occurrences.Add(occurrence));

   public ImmutableArray<string> Occurrences => _monitor.Read(() => _occurrences.ToImmutableArray());

   public async Task AwaitAsync(string occurrence, int times = 1)
   {
      if(!await _monitor.TryAwaitAsync(() => _occurrences.Count(it => it == occurrence) >= times, waitTimeout: new WaitTimeout(_timeout)))
         throw new TimeoutException($"Waited {_timeout} for '{occurrence}' to happen {times} time(s). What happened: {string.Join(", ", Occurrences)}");
   }

   public async Task WaitForPossibleOccurrenceAsync(string occurrence, TimeSpan time) =>
      await _monitor.TryAwaitAsync(() => _occurrences.Contains(occurrence), waitTimeout: new WaitTimeout(time));
}
