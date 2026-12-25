using System.Runtime.CompilerServices;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.SystemBX;
using Compze.Tessaging.Engine;

namespace Compze.Tessaging.Tests.Infrastructure.Wiring;

public static class EngineContainerShutdown
{
   static readonly ConditionalWeakTable<IDependencyInjectionContainer, object> ShutdownRequests = new();

   extension(IDependencyInjectionContainer @this)
   {
      public async Task StopEngineAndDisposeAsync()
      {
         if(!ShutdownRequests.TryAdd(@this, new object())) return;
         await FailureGatherer.RunEachAsync("Both the engine's stop and the container's disposal failed.",
                                            @this.StopEngineAsync,
                                            () => @this.DisposeAsync().AsTask());
      }

      public async Task StopEngineAsync()
      {
         var engine = @this.RootResolver.Resolve<ILocalTessagingEngine>();
         if(!engine.Stopped.IsCompleted) await engine.StopAsync();
      }

      public async Task UseThenStopEngineAndDisposeAsync(Action<IDependencyInjectionContainer> use)
      {
         try { use(@this); }
         finally { await @this.StopEngineAndDisposeAsync(); }
      }
   }
}
