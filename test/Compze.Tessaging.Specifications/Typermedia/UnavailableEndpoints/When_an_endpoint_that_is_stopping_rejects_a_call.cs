using Compze.Must;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia.EndpointAddressed;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract class When_an_endpoint_that_is_stopping_rejects_a_call : ReplacedServerSpecification
{
   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      await Server.StartStoppingAsync();
   }

   public class and_the_endpoints_next_process_starts : When_an_endpoint_that_is_stopping_rejects_a_call
   {
      async Task AssertSuccessorExecutesOnceAsync<TResult>(string tessageType, Func<IRemotableTypermediaNavigator, Task<TResult>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         var successor = await StartServerInstanceAsync();
         await DiscoverSuccessorAsync(successor);

         await outcome.WaitAsync(WaitTimeout);
         successor.Executed.Must().SequenceEqual([tessageType]);
         Server.Executed.Must().BeEmpty();
      }

      [PCTForEachCaller] public Task it_executes_an_asynchronous_tuery_once() =>
         AssertSuccessorExecutesOnceAsync(nameof(NumberTuery), navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task it_executes_a_synchronous_tuery_once() =>
         AssertSuccessorExecutesOnceAsync(nameof(NumberTuery), navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      [PCTForEachCaller] public Task it_executes_an_asynchronous_tommand_with_a_result_once() =>
         AssertSuccessorExecutesOnceAsync(nameof(RecordNumberTommand), navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));

      [PCTForEachCaller] public Task it_executes_a_synchronous_tommand_with_a_result_once() =>
         AssertSuccessorExecutesOnceAsync(nameof(RecordNumberTommand), navigator => CallSynchronously(() => navigator.Post(RecordNumberTommand.Create(1))));

      [PCTForEachCaller] public Task it_executes_an_asynchronous_tommand_without_a_result_once() =>
         AssertSuccessorExecutesOnceAsync(nameof(RecordNumberVoidTommand), async navigator =>
         {
            await navigator.PostAsync(RecordNumberVoidTommand.Create(1));
            return "posted";
         });

      [PCTForEachCaller] public Task it_executes_a_synchronous_tommand_without_a_result_once() =>
         AssertSuccessorExecutesOnceAsync(nameof(RecordNumberVoidTommand), navigator => CallSynchronously(() =>
         {
            navigator.Post(RecordNumberVoidTommand.Create(1));
            return "posted";
         }));
   }

   public class and_the_endpoints_next_process_listens_at_the_same_address : When_an_endpoint_that_is_stopping_rejects_a_call
   {
      DeliveryRelay _relay = null!;

      protected override async Task<EndpointAddress> GetDiscoveredAddressAsync(BestEffortEndpoint server)
      {
         _relay = await StartRelayAsync(server);
         return _relay.Address;
      }

      async Task AssertSuccessorExecutesOnceAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         var successor = await StartServerInstanceAsync();
         _relay.Destination = successor.Endpoint.Address!;
         //The Caller queries the address again. Dropping that query ends the Caller's connection through the relay to the
         //stopping process.
         _relay.Interrupt(DeliveryRelay.Exchange.Advertisement, DeliveryRelay.ExchangePhase.Request).Drop();
         await ReconcileUntilCompletedAsync(outcome);

         successor.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
         Server.Executed.Must().BeEmpty();
      }

      [PCTForEachCaller] public Task it_executes_an_asynchronous_tuery_once() => AssertSuccessorExecutesOnceAsync(navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task it_executes_a_synchronous_tuery_once() => AssertSuccessorExecutesOnceAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));
   }

   public class and_no_next_process_of_the_endpoint_starts : When_an_endpoint_that_is_stopping_rejects_a_call
   {
      async Task AssertFailsOnTimeoutAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         await AdvanceToEndOfTimeoutAsync(outcome, remaining: HandlerTimeout);
         var failure = await GetFailureAsync<HandlerUnavailableException>(outcome);
         failure.Message.Must().Contain(ServerDeclaration.Id.ToString()).Contain("known but currently unavailable");
         failure.InnerException.Must().BeAssignableTo<EndpointStoppingBeforeExecutionException>();
         Server.Executed.Must().BeEmpty();
      }

      [PCTForEachCaller] public async Task the_callers_next_call_fails_for_the_same_reason()
      {
         await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         var nextCall = Navigator.PostAsync(RecordNumberTommand.Create(1));
         await AwaitCallWaitingForEndpointAsync(nextCall, previousTimedWaitCount);
         Clock.Advance(HandlerTimeout);
         (await GetFailureAsync<HandlerUnavailableException>(nextCall)).InnerException.Must().BeAssignableTo<EndpointStoppingBeforeExecutionException>();
      }

      [PCTForEachCaller] public Task an_asynchronous_call_fails_when_the_handler_availability_timeout_ends_saying_that_the_endpoint_is_down() =>
         AssertFailsOnTimeoutAsync(navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task a_synchronous_call_fails_when_the_handler_availability_timeout_ends_saying_that_the_endpoint_is_down() =>
         AssertFailsOnTimeoutAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      async Task AssertCancellationEndsWaitAsync(Func<IRemotableTypermediaNavigator, CancellationToken, Task<NumberResource>> call)
      {
         using var caller = new CancellationTokenSource();
         var outcome = await StartWaitingCallAsync(navigator => call(navigator, caller.Token));
         await caller.CancelAsync();
         var cancellation = await GetFailureAsync<RemoteCallCanceledException>(outcome);
         cancellation.MayHaveExecuted.Must().BeFalse();
         cancellation.CancellationToken.Must().Be(caller.Token);
      }

      [PCTForEachCaller] public Task cancelling_an_asynchronous_call_ends_its_wait_saying_that_it_was_not_executed() =>
         AssertCancellationEndsWaitAsync((navigator, cancellationToken) => navigator.GetAsync(new NumberTuery(), cancellationToken));

      [PCTForEachCaller] public Task cancelling_a_synchronous_call_ends_its_wait_saying_that_it_was_not_executed() =>
         AssertCancellationEndsWaitAsync((navigator, cancellationToken) => CallSynchronously(() => navigator.Get(new NumberTuery(), cancellationToken)));

      async Task AssertDeadlineEndsWaitAsync(Func<IRemotableTypermediaNavigator, RemoteCallDeadline, Task<NumberResource>> call)
      {
         var deadline = RemoteCallDeadline.Seconds(10, Clock);
         var outcome = await StartWaitingCallAsync(navigator => call(navigator, deadline));
         Clock.Advance(TimeSpan.FromSeconds(10));
         ((await GetFailureAsync<TessageNotExecutedException>(outcome)).InnerException is TimeoutException).Must().BeTrue();
      }

      [PCTForEachCaller] public Task the_deadline_of_an_asynchronous_call_ends_its_wait_saying_that_it_was_not_executed() =>
         AssertDeadlineEndsWaitAsync((navigator, deadline) => navigator.GetAsync(new NumberTuery(), deadline: deadline));

      [PCTForEachCaller] public Task the_deadline_of_a_synchronous_call_ends_its_wait_saying_that_it_was_not_executed() =>
         AssertDeadlineEndsWaitAsync((navigator, deadline) => CallSynchronously(() => navigator.Get(new NumberTuery(), deadline: deadline)));
   }

   public class and_another_endpoint_handles_the_calls_type : When_an_endpoint_that_is_stopping_rejects_a_call
   {
      readonly OtherServerDeclaration _otherServerDeclaration = new();
      BestEffortEndpoint _otherServer = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _otherServer = await StartOtherServerAsync(_otherServerDeclaration);
         await DiscoverAsync(new ControlledEndpointDiscovery.Peer(Server.Endpoint, typeof(RecordNumberTommand)),
                             new ControlledEndpointDiscovery.Peer(_otherServer, typeof(SecondEndpointOnlyTuery)));
      }

      async Task AssertAddressedEndpointSuccessorExecutesAsync(Func<IRemotableTypermediaNavigator, Task<DocumentResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         var successor = await StartServerInstanceAsync();
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, successor.Endpoint.Address!);
         await ReconcileUntilCompletedAsync(outcome);

         (await outcome).Editor.Must().Be(ServerDeclaration.Name);
         successor.Executed.Must().SequenceEqual([nameof(GetDocumentTuery)]);
         _otherServerDeclaration.Executed.Must().Be(0);
      }

      [PCTForEachCaller] public Task an_asynchronous_call_addressed_to_the_stopping_endpoint_waits_for_that_endpoints_next_process() =>
         AssertAddressedEndpointSuccessorExecutesAsync(navigator => navigator.GetAsync(new GetDocumentTuery(ServerDeclaration.Id, "a.md")));

      [PCTForEachCaller] public Task a_synchronous_call_addressed_to_the_stopping_endpoint_waits_for_that_endpoints_next_process() =>
         AssertAddressedEndpointSuccessorExecutesAsync(navigator => CallSynchronously(() => navigator.Get(new GetDocumentTuery(ServerDeclaration.Id, "a.md"))));

      [PCTForEachCaller] public async Task a_call_addressed_to_the_stopping_endpoint_fails_when_the_timeout_ends_saying_that_the_endpoint_is_unavailable()
      {
         var outcome = await StartWaitingCallAsync(navigator => navigator.GetAsync(new GetDocumentTuery(ServerDeclaration.Id, "a.md")));
         await AdvanceToEndOfTimeoutAsync(outcome, remaining: HandlerTimeout);
         var failure = await GetFailureAsync<HandlerUnavailableException>(outcome);
         failure.Message.Must().Contain(ServerDeclaration.Id.ToString()).NotContain(OtherServerDeclaration.Id.ToString());
         failure.InnerException.Must().BeAssignableTo<EndpointStoppingBeforeExecutionException>();
         _otherServerDeclaration.Executed.Must().Be(0);
      }

      [PCTForEachCaller] public async Task a_call_that_had_waited_before_the_stopping_endpoint_rejected_it_waits_only_for_the_rest_of_the_timeout()
      {
         var outcome = Navigator.GetAsync(new NumberTuery());
         await Clock.AwaitTimedWaitAsync(HandlerTimeout);
         Clock.Advance(TimeSpan.FromSeconds(40));
         AssertStillWaiting(outcome);
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         Discovery.Registry.RetractEndpointAddress(OtherServerDeclaration.Id, _otherServer.Address!);
         await ReconcileUntilCompletedAsync(AwaitCallWaitingForEndpointAsync(outcome, previousTimedWaitCount));
         AssertStillWaiting(outcome);

         await AdvanceToEndOfTimeoutAsync(outcome, remaining: TimeSpan.FromSeconds(20));
         await GetFailureAsync<HandlerUnavailableException>(outcome);
      }
   }

   public class and_the_caller_stops : When_an_endpoint_that_is_stopping_rejects_a_call
   {
      async Task AssertStoppingCallerEndsWaitAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         var stopTask = Caller.StopAsync();
         (await GetFailureAsync<HandlerUnavailableException>(outcome)).InnerException.Must().BeAssignableTo<EndpointStoppingBeforeExecutionException>();
         await stopTask.WaitAsync(WaitTimeout);
      }

      [PCTForEachCaller] public Task an_asynchronous_call_that_waits_for_the_next_process_fails_with_its_rejection() =>
         AssertStoppingCallerEndsWaitAsync(navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task a_synchronous_call_that_waits_for_the_next_process_fails_with_its_rejection() =>
         AssertStoppingCallerEndsWaitAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      [PCT] public async Task the_stop_does_not_wait_for_a_handler_whose_call_waits_for_the_next_process()
      {
         var callToHandler = await StartCallToCallerHandlerAsync();
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         AllowCallerHandlerToCallServer();
         await AwaitCallWaitingForEndpointAsync(callToHandler, previousTimedWaitCount);
         AssertStillWaiting(callToHandler);

         await Caller.StopAsync().WaitAsync(WaitTimeout);
         (await GetFailureAsync<TessageHandlerFailedException>(callToHandler)).Message.Must().Contain(nameof(HandlerUnavailableException)).Contain(nameof(EndpointStoppingBeforeExecutionException));
      }

      [PCT] public async Task a_handlers_call_that_is_rejected_after_the_stop_has_begun_fails_at_once()
      {
         var callToHandler = await StartCallToCallerHandlerAsync();
         var stopTask = Caller.StopAsync();
         AllowCallerHandlerToCallServer();

         await stopTask.WaitAsync(WaitTimeout);
         (await GetFailureAsync<TessageHandlerFailedException>(callToHandler)).Message.Must().Contain(nameof(HandlerUnavailableException)).Contain(nameof(EndpointStoppingBeforeExecutionException));
      }
   }
}
