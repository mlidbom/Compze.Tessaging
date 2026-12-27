using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_the_sender_sends_exactly_once_tommands_synchronously() : ExactlyOnceSenderAndReceiverSpecification(null)
{
   protected override async Task InitializeAsyncInternal()
   {
      await StartHostAsync();
      Send(1);
      Send(2);
      Send(3);
      await HandledGate.AwaitPassedThroughCountEqualToAsync(3, timeout: WaitTimeout.Seconds(30));
      //Disposes the host only when no tessages are in flight, so that a tommand that is delivered again and handled twice is
      //detected.
      await DisposeHostAsync();
   }

   [PCT] public void the_receiver_handles_each_tommand_once_in_the_order_they_were_sent() =>
      HandledTommandNumbers.Must().SequenceEqual([1, 2, 3]);
}
