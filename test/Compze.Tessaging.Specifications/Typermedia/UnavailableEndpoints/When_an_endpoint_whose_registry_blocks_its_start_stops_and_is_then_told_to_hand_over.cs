using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public class When_an_endpoint_whose_registry_blocks_its_start_stops_and_is_then_told_to_hand_over : SlowTuerySpecification
{
   readonly BlockingEndpointRegistry _serverRegistry = new();
   Task _serverStart = Task.CompletedTask;

   private protected override async Task<ServerInstance> StartServerAsync()
   {
      var server = new ServerInstance(ServerClock, _serverRegistry);
      Disposables.Add(server);
      _serverStart = Task.Run(() => server.Endpoint.StartAsync());
      await _serverRegistry.ReadStarted.WaitAsync(WaitTimeout);
      return server;
   }

   protected override async Task DisposeAsyncInternal()
   {
      _serverRegistry.Release();
      await base.DisposeAsyncInternal();
      _serverRegistry.Dispose();
   }

   [PCTForEachCaller] public async Task it_cancels_a_slow_tuery_a_second_after_the_stop_began_though_it_has_not_retracted_its_address_yet()
   {
      var tuery = await StartTueryAsync();
      var previousTimedWaitCount = Clock.StartedTimedWaitCount;
      var stopTask = Server.Endpoint.StopAsync();
      var handover = await StartHandoverAsync();
      StopClock.Advance(SlowTueryThreshold);

      await AwaitCallWaitingForEndpointAsync(tuery, previousTimedWaitCount);
      AssertStillWaiting(tuery);
      Server.Greeting.IsCancelled.Must().BeTrue();
      _serverStart.IsCompleted.Must().BeFalse();

      _serverRegistry.Release();
      await InvokingAsync(() => _serverStart.WaitAsync(WaitTimeout)).Must().ThrowAsync<OperationCanceledException>();
      await stopTask.WaitAsync(WaitTimeout);
      await handover.WaitAsync(WaitTimeout);
   }

   sealed class BlockingEndpointRegistry : IEndpointRegistry, IDisposable
   {
      readonly ManualResetEventSlim _release = new();
      readonly TaskCompletionSource _readStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

      internal Task ReadStarted => _readStarted.Task;
      internal void Release() => _release.Set();

      public IEnumerable<EndpointAddress> ServerEndpointAddresses
      {
         get
         {
            _readStarted.TrySetResult();
            _release.Wait();
            return [];
         }
      }

      public void Dispose() => _release.Dispose();
   }
}
