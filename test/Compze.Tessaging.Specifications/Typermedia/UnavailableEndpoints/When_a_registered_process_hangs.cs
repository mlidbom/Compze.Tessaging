using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>The Caller's registry lists a process that accepts the Caller's connection, and never answers which endpoint it is.</summary>
public abstract class When_a_registered_process_hangs : CallerSpecification
{
   ///<summary>How long a process has to answer which endpoint it is.</summary>
   static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(15);

   readonly NonRespondingPeer _hangingProcess = NonRespondingPeer.StartListeningOnMatrixTransport();

   private protected When_a_registered_process_hangs()
   {
      Disposables.Add(_hangingProcess);
      Discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _hangingProcess.Address);
   }

   async Task AwaitQuestionAsync()
   {
      using var timeout = new CancellationTokenSource(WaitTimeout);
      await _hangingProcess.AwaitRequestAsync(timeout.Token);
   }

   public class before_the_caller_starts : When_a_registered_process_hangs
   {
      protected override Task InitializeAsyncInternal() => Task.CompletedTask;

      [PCTForEachCaller] public async Task a_call_to_another_registered_endpoint_is_executed_though_the_process_has_not_answered()
      {
         var server = await StartServerInstanceAsync();
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, server.Endpoint.Address!);
         var starting = Caller.StartAsync();
         await AwaitQuestionAsync();

         //An endpoint calls nobody before it has started, which it has once the process has used up its time to answer.
         if(Caller is CallingEndpoint) await AdvanceUntilCompletedAsync(starting);
         await starting;
         (await Navigator.GetAsync(new NumberTuery()).WaitAsync(WaitTimeout)).Value.Must().Be(1);
      }

      [PCT] public async Task an_endpoint_starts_once_the_process_has_used_up_its_time_to_answer()
      {
         var starting = Caller.StartAsync();
         await AwaitQuestionAsync();
         var passes = 0;
         await ReconcileUntilAsync(() => ++passes == 5); //The process fails to answer long after the endpoint last asked, so it's asked again at once.
         Clock.Advance(AnswerTimeout - TimeSpan.FromSeconds(1));
         starting.IsCompleted.Must().BeFalse();
         await AdvanceUntilCompletedAsync(starting);
      }

      ///<summary>Advances the clock by a second at a time: the time to answer may begin to count only after the process has got the question.</summary>
      async Task AdvanceUntilCompletedAsync(Task task)
      {
         using var timeout = new CancellationTokenSource(WaitTimeout);
         while(!task.IsCompleted)
         {
            Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
         }
         await task;
      }
   }

   ///<summary>The process is listed only once the Caller has started.</summary>
   public class while_the_caller_runs : CallerSpecification
   {
      readonly NonRespondingPeer _hangingProcess = NonRespondingPeer.StartListeningOnMatrixTransport();

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         Disposables.Add(_hangingProcess);
         Discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _hangingProcess.Address);
         using var timeout = new CancellationTokenSource(WaitTimeout);
         await ReconcileUntilCompletedAsync(_hangingProcess.AwaitRequestAsync(timeout.Token));
      }

      [PCTForEachCaller] public async Task an_endpoint_that_starts_meanwhile_is_found_and_called()
      {
         var call = Navigator.GetAsync(new NumberTuery());
         var server = await StartServerInstanceAsync();
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, server.Endpoint.Address!);
         (await call.WaitAsync(WaitTimeout)).Value.Must().Be(1);
      }

      [PCTForEachCaller] public async Task the_next_process_of_an_endpoint_that_is_replaced_meanwhile_executes_a_waiting_call()
      {
         var server = await StartServerInstanceAsync();
         await DiscoverAsync(new ControlledEndpointDiscovery.Peer(server.Endpoint, typeof(NumberTuery)));
         await server.BeginStopAsync();
         var waitsBefore = Clock.TimedWaitsBegun;
         var call = Navigator.PostAsync(RecordNumberTommand.Create(1));
         await AwaitWaitingForEndpointAsync(call, waitsBefore);

         var next = await StartServerInstanceAsync();
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, next.Endpoint.Address!);
         await call.WaitAsync(WaitTimeout);
         next.Executed.Must().SequenceEqual([nameof(RecordNumberTommand)]);
      }

      [PCTForEachCaller] public async Task a_call_that_no_endpoint_handles_fails_when_the_timeout_ends_and_names_the_process_once_its_time_to_answer_is_up()
      {
         Clock.Advance(AnswerTimeout);
         await AwaitFailedConnectionAsync();
         var call = Navigator.GetAsync(new NumberTuery());
         await AdvanceToEndOfTimeoutAsync(call, remaining: HandlerTimeout);
         (await GetFailureAsync<NoHandlerForTypermediaTypeException>(call)).FailedConnections[_hangingProcess.Address].Must().BeAssignableTo<TimeoutException>();
      }

      ///<summary>Waits until the Caller has recorded that the process didn't answer in time, which only a failing call shows.</summary>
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
