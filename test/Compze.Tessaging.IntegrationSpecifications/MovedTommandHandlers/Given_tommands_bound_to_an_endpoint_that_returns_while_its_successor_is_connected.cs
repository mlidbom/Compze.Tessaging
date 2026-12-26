using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

namespace Compze.Tessaging.IntegrationSpecifications.MovedTommandHandlers;

public class Given_tommands_bound_to_an_endpoint_that_returns_while_its_successor_is_connected : MovedTommandHandlerSpecification
{
   IReadOnlyList<string> _handledByOriginal = [];
   IReadOnlyList<string> _handledBySuccessor = [];

   protected override async Task InitializeAsyncInternal()
   {
      await StartSenderAsync();
      await Original.StartAsync();
      await AwaitSenderIsConnectedToAsync(Original);
      await Original.StopAsync();
      foreach(var number in new[] { 1, 2, 3 }) await SendAsync(number);

      await Successor.StartAsync();
      await AwaitSenderIsConnectedToAsync(Successor);
      await SendAsync(4);
      _handledBySuccessor = await Successor.AwaitNextHandledAsync(1);

      await Original.StartAsync();
      await AwaitSenderIsConnectedToAsync(Original, Successor);
      _handledByOriginal = await Original.AwaitNextHandledAsync(3);
   }

   [PCT] public void the_endpoint_handles_them_in_the_order_they_were_sent() => _handledByOriginal.Must().SequenceEqual(["tommand 1", "tommand 2", "tommand 3"]);

   [PCT] public void the_successor_handles_only_the_one_sent_while_it_alone_was_connected() => _handledBySuccessor.Must().SequenceEqual(["tommand 4"]);

   public class and_another_is_sent_before_the_successor_stops : Given_tommands_bound_to_an_endpoint_that_returns_while_its_successor_is_connected
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var send = await StartWaitingSendAsync(5);
         await Successor.StopAsync();
         await send.Completion;
      }

      [PCT] public async Task the_endpoint_handles_that_one_next() => (await Original.AwaitNextHandledAsync(1)).Must().SequenceEqual(["tommand 5"]);
   }
}
