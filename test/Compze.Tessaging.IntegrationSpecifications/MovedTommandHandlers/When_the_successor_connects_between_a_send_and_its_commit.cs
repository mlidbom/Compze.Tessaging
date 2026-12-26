using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

namespace Compze.Tessaging.IntegrationSpecifications.MovedTommandHandlers;

public abstract class When_the_successor_connects_between_a_send_and_its_commit : MovedTommandHandlerSpecification
{
   UncommittedSend _send = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await Original.StartAsync();
      await StartSenderAsync();
      await AwaitSenderIsConnectedToAsync(Original);
      _send = await StartUnitOfWorkThatSendsAsync(1);
      await Successor.StartAsync();
      await AwaitSenderIsConnectedToAsync(Original, Successor);
   }

   public class and_the_original_stays_connected : When_the_successor_connects_between_a_send_and_its_commit
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await _send.CommitAsync();
      }

      [PCT] public async Task the_original_handles_the_tommand() => (await Original.AwaitNextHandledAsync(1)).Must().SequenceEqual(["tommand 1"]);
   }

   public class and_the_original_stops_before_the_commit : When_the_successor_connects_between_a_send_and_its_commit
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await Original.StopAsync();
         await _send.CommitAsync();
         await SendAsync(2);
      }

      [PCT] public async Task the_successor_handles_only_the_next_one_and_the_original_handles_the_first_when_it_returns()
      {
         (await Successor.AwaitNextHandledAsync(1)).Must().SequenceEqual(["tommand 2"]);
         await Original.StartAsync();
         (await Original.AwaitNextHandledAsync(1)).Must().SequenceEqual(["tommand 1"]);
      }
   }
}
