using Compze.DependencyInjection;
using Compze.Internals.Testing.Utilities.Awaiting;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Typermedia;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public class When_an_endpoint_stops_without_a_successor_while_it_executes_a_tuery : SlowTuerySpecification
{
   readonly TemporaryEndpointRegistry _announcements = new();

   private protected override async Task<ServerInstance> StartServerAsync()
   {
      var server = new ServerInstance(ServerClock, announcer: _announcements.Registry);
      Disposables.Add(server);
      await server.Endpoint.StartAsync();
      return server;
   }

   protected override async Task DisposeAsyncInternal()
   {
      await base.DisposeAsyncInternal();
      _announcements.Dispose();
   }

   async Task<Task> StartStopAsync(Func<Endpoint, Task> stop)
   {
      var stopTask = stop(Server.Endpoint);
      await StopClock.AwaitTimedWaitAsync(StopTimeout);
      await _announcements.Registry.PollAwaitAsync(it => !it.ServerEndpointAddresses.Any());
      return stopTask;
   }

   async Task AssertServerExecutesSlowTueryAsync(Func<Endpoint, Task> stop, Func<Task>? afterRetraction = null)
   {
      var tuery = await StartTueryAsync();
      var stopTask = await StartStopAsync(stop);
      var secondStopTask = afterRetraction?.Invoke() ?? Task.CompletedTask;
      StopClock.Advance(StopTimeout - TimeSpan.FromMilliseconds(1));
      //If the stop cancelled the tuery, the cancellation would begin before this call to the endpoint itself does.
      await Server.Endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new NumberTuery());
      Server.Greeting.IsCancelled.Must().BeFalse();
      Server.ReleaseGreeting();

      (await tuery.WaitAsync(WaitTimeout)).Message.Must().Be("Greta");
      await stopTask.WaitAsync(WaitTimeout);
      await secondStopTask.WaitAsync(WaitTimeout);
   }

   [PCTForEachCaller] public Task StopAsync_lets_a_tuery_run_for_almost_30_seconds_and_the_caller_gets_its_result() =>
      AssertServerExecutesSlowTueryAsync(it => it.StopAsync());

   [PCTForEachCaller] public Task disposal_lets_a_tuery_run_for_almost_30_seconds_and_the_caller_gets_its_result() =>
      AssertServerExecutesSlowTueryAsync(it => it.DisposeAsync().AsTask());

   [PCTForEachCaller] public Task a_handover_requested_after_the_endpoint_has_retracted_its_address_waits_for_the_tuery_and_the_caller_gets_its_result() =>
      AssertServerExecutesSlowTueryAsync(it => it.StopAsync(), afterRetraction: () => Server.Endpoint.HandOverToSuccessorAsync(SuccessorAnnouncementTimeout));
}
