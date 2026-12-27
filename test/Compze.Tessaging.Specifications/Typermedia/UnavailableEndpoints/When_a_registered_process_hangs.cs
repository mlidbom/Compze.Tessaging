using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.FramedConnections;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract class When_a_registered_process_hangs : CallerSpecification
{
   static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(15);

   readonly TestServerPeer _hangingProcess = TestServerPeer.CreateForCurrentTransport();

   private protected When_a_registered_process_hangs()
   {
      Disposables.Add(_hangingProcess);
      Discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _hangingProcess.Address);
   }

   static async Task AwaitDiscoveryQueryAsync(TestServerPeer process)
   {
      using var timeout = new CancellationTokenSource(WaitTimeout);
      await process.AcceptExchangesAsync(window: 2, timeout.Token);
      await process.ReadRequestIdAsync(timeout.Token);
   }

   public class before_the_caller_starts : When_a_registered_process_hangs
   {
      protected override Task InitializeAsyncInternal() => Task.CompletedTask;

      [PCTForEachCaller] public async Task a_call_to_another_registered_endpoint_is_executed_though_the_process_has_not_answered()
      {
         var server = await StartServerInstanceAsync();
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, server.Endpoint.Address!);
         var startTask = Caller.StartAsync();
         await AwaitDiscoveryQueryAsync(_hangingProcess);

         //An endpoint makes no calls before it has started. It starts only when the time that the process has to respond has
         //passed.
         if(Caller is CallingEndpoint) Clock.Advance(QueryTimeout);
         await startTask.WaitAsync(WaitTimeout);
         var call = Navigator.GetAsync(new NumberTuery());
         await ReconcileUntilCompletedAsync(call); //If the server hadn't responded yet when the clock was advanced, its time to respond has passed too, and it is then queried again.
         (await call).Value.Must().Be(1);
      }

      [PCT] public async Task an_endpoint_starts_once_the_process_has_used_up_its_time_to_answer()
      {
         var startTask = Caller.StartAsync();
         await AwaitDiscoveryQueryAsync(_hangingProcess);
         var passes = 0;
         await ReconcileUntilAsync(() => ++passes == 5); //After these passes, the endpoint no longer counts its query as recent. So when the process fails to respond, the endpoint queries it again at once.
         Clock.Advance(QueryTimeout - TimeSpan.FromSeconds(1));
         startTask.IsCompleted.Must().BeFalse();
         Clock.Advance(TimeSpan.FromSeconds(1));
         await startTask.WaitAsync(WaitTimeout);
      }
   }

   public class while_the_caller_runs : CallerSpecification
   {
      readonly TestServerPeer _hangingProcess = TestServerPeer.CreateForCurrentTransport();

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         Disposables.Add(_hangingProcess);
         Discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _hangingProcess.Address);
         await ReconcileUntilCompletedAsync(AwaitDiscoveryQueryAsync(_hangingProcess));
      }

      [PCTForEachCaller] public async Task an_endpoint_that_starts_meanwhile_is_found_and_called()
      {
         var call = Navigator.GetAsync(new NumberTuery());
         var server = await StartServerInstanceAsync();
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, server.Endpoint.Address!);
         await ReconcileUntilCompletedAsync(call);
         (await call).Value.Must().Be(1);
      }

      [PCTForEachCaller] public async Task the_next_process_of_an_endpoint_that_is_replaced_meanwhile_executes_a_waiting_call()
      {
         var server = await StartServerInstanceAsync();
         await DiscoverAsync(new ControlledEndpointDiscovery.Peer(server.Endpoint, typeof(NumberTuery)));
         await server.StartStoppingAsync();
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         var call = Navigator.PostAsync(RecordNumberTommand.Create(1));
         await AwaitCallWaitingForEndpointAsync(call, previousTimedWaitCount);

         var successor = await StartServerInstanceAsync();
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, successor.Endpoint.Address!);
         await ReconcileUntilCompletedAsync(call);
         successor.Executed.Must().SequenceEqual([nameof(RecordNumberTommand)]);
      }

      [PCTForEachCaller] public async Task a_call_that_no_endpoint_handles_fails_when_the_timeout_ends_and_names_the_process_once_its_time_to_answer_is_up()
      {
         Clock.Advance(QueryTimeout);
         await AwaitFailedConnectionAsync();
         var call = Navigator.GetAsync(new NumberTuery());
         await AdvanceToEndOfTimeoutAsync(call, remaining: HandlerTimeout);
         (await GetFailureAsync<NoHandlerForTypermediaTypeException>(call)).FailedConnections[_hangingProcess.Address].Must().BeAssignableTo<TimeoutException>();
      }

      async Task AwaitFailedConnectionAsync()
      {
         using var timeout = new CancellationTokenSource(WaitTimeout);
         while(true)
         {
            var call = Navigator.GetAsync(new NumberTuery());
            await AdvanceToEndOfTimeoutAsync(call, remaining: HandlerTimeout);
            if((await GetFailureAsync<NoHandlerForTypermediaTypeException>(call)).FailedConnections.ContainsKey(_hangingProcess.Address)) return;
            timeout.Token.ThrowIfCancellationRequested();
         }
      }
   }
}
