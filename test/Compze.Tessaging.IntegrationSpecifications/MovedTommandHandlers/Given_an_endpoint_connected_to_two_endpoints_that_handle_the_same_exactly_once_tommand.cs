using Compze.Must;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.IntegrationSpecifications.MovedTommandHandlers;

public class Given_an_endpoint_connected_to_two_endpoints_that_handle_the_same_exactly_once_tommand : MovedTommandHandlerSpecification
{
   protected override async Task InitializeAsyncInternal()
   {
      await Original.StartAsync();
      await Successor.StartAsync();
      await StartSenderAsync();
      await AwaitSenderConnectionsAsync(Original, Successor);
   }

   [PCT] public async Task it_is_not_ready_to_send_the_tommand_and_the_exception_says_that_both_are_connected() =>
      (await InvokingAsync(() => AwaitTommandReadinessAsync(timeout: TimeSpan.Zero)).Must().ThrowAsync<EndpointNotReadyException>())
      .Which.Message.Must().Contain(nameof(MovedTommand))
      .Contain("more than one connected endpoint handles it")
      .Contain(Original.Id.ToString())
      .Contain(Successor.Id.ToString());

   [PCT] public async Task readiness_that_it_awaits_completes_when_one_of_them_stops()
   {
      var readiness = await StartWaitingForTommandReadinessAsync();
      await Original.StopAsync();
      await readiness.Completion;
   }

   public abstract class with_a_waiting_send : Given_an_endpoint_connected_to_two_endpoints_that_handle_the_same_exactly_once_tommand
   {
      protected WaitingOperation Send { get; private set; } = null!;

      protected abstract Task<WaitingOperation> StartWaitingSendOfTommand1Async();

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         Send = await StartWaitingSendOfTommand1Async();
      }

      protected async Task<string> GetSendFailureMessageAsync() => (await InvokingAsync(() => Send.Completion).Must().ThrowAsync<Exception>()).Which.Message;

      protected async Task AssertSendFailsOnTimeoutAsync()
      {
         Send.ExpireTimeout();
         (await GetSendFailureMessageAsync()).Must().Contain(nameof(MovedTommand))
                                             .Contain("More than one connected endpoint")
                                             .Contain(Original.Id.ToString())
                                             .Contain(Successor.Id.ToString())
                                             .Contain("handler-availability timeout")
                                             .Contain("stop the one that should no longer handle the type");
      }

      protected async Task AssertSendFailsImmediatelyOnSenderStopAsync()
      {
         var stop = Sender.StopAsync();
         (await GetSendFailureMessageAsync()).Must().Contain("More than one connected endpoint").Contain("the endpoint was stopping");
         await stop;
      }

      protected async Task AssertSendBindsToRemainingEndpointAfterStopAsync(HandlingEndpoint stoppingEndpoint, HandlingEndpoint remainingEndpoint)
      {
         await stoppingEndpoint.StopAsync();
         await Send.Completion;
         (await remainingEndpoint.AwaitNextHandledAsync(1)).Must().SequenceEqual(["tommand 1"]);
      }
   }

   public class when_it_sends_the_tommand_synchronously : with_a_waiting_send
   {
      protected override Task<WaitingOperation> StartWaitingSendOfTommand1Async() => StartWaitingSynchronousSendAsync(1);

      [PCT] public Task the_send_fails_when_the_timeout_expires_naming_both_and_saying_what_to_do() => AssertSendFailsOnTimeoutAsync();
      [PCT] public Task the_send_fails_at_once_when_the_sender_stops() => AssertSendFailsImmediatelyOnSenderStopAsync();
      [PCT] public Task the_successor_handles_the_tommand_when_the_original_stops() => AssertSendBindsToRemainingEndpointAfterStopAsync(Original, Successor);
   }

   public class when_it_sends_the_tommand : with_a_waiting_send
   {
      protected override Task<WaitingOperation> StartWaitingSendOfTommand1Async() => StartWaitingSendAsync(1);

      [PCT] public Task the_send_fails_when_the_timeout_expires_naming_both_and_saying_what_to_do() => AssertSendFailsOnTimeoutAsync();
      [PCT] public Task the_send_fails_at_once_when_the_sender_stops() => AssertSendFailsImmediatelyOnSenderStopAsync();
      [PCT] public Task the_successor_handles_the_tommand_when_the_original_stops() => AssertSendBindsToRemainingEndpointAfterStopAsync(Original, Successor);
      [PCT] public Task the_original_handles_the_tommand_when_the_successor_stops() => AssertSendBindsToRemainingEndpointAfterStopAsync(Successor, Original);

      public class and_the_send_has_failed_and_the_original_then_stops : when_it_sends_the_tommand
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            Send.ExpireTimeout();
            await GetSendFailureMessageAsync();
            await Original.StopAsync();
         }

         [PCT] public async Task the_successor_handles_the_next_tommand_and_never_the_failed_one()
         {
            await SendAsync(2);
            (await Successor.AwaitNextHandledAsync(1)).Must().SequenceEqual(["tommand 2"]);
         }
      }

      public class and_the_original_is_then_replaced_by_a_version_that_does_not_handle_it : when_it_sends_the_tommand
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await Original.StopAsync();
            await Send.Completion;
            await Original.StartAsync(handlesMovedTommand: false);
            await AwaitSenderConnectionsAsync(Original, Successor);
         }

         [PCT] public async Task the_successor_handles_it_and_the_next_one()
         {
            await SendAsync(2);
            (await Successor.AwaitNextHandledAsync(2)).Must().SequenceEqual(["tommand 1", "tommand 2"]);
         }

         [PCT] public Task the_endpoint_is_ready_to_send_the_tommand() => AwaitTommandReadinessAsync(timeout: TimeSpan.Zero);
      }
   }
}
