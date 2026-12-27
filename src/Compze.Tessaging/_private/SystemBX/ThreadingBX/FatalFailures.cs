using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints;
using Compze.Threading.ResourceAccess;

namespace Compze.Tessaging._private.SystemBX.ThreadingBX;

class FatalFailures
{
   internal static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<FatalFailures>().CreatedBy(() => new FatalFailures()));

   readonly IThreadShared<List<Exception>> _reported = IThreadShared.New(new List<Exception>());
   readonly TaskCompletionSource _firstReported = new(TaskCreationOptions.RunContinuationsAsynchronously);

   internal void Report(Exception fatalFailure)
   {
      _reported.Locked(it => it.Add(fatalFailure));
      this.Log().Critical(fatalFailure, "A fatal failure occurred. The engine stops, and so does its endpoint, if it has one.");
      _firstReported.TrySetResult();
   }

   internal Task FirstReported => _firstReported.Task;

   internal IReadOnlyList<Exception> Reported => _reported.Locked(it => (IReadOnlyList<Exception>)[..it]);
}
