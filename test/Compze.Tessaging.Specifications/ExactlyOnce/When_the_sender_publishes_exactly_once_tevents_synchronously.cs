using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_the_sender_publishes_exactly_once_tevents_synchronously() : ExactlyOnceSenderAndReceiverSpecification(null)
{
   protected override async Task InitializeAsyncInternal()
   {
      await StartHostAsync();
      PublishInUnitOfWork(new NumberedExactlyOnceTevent(1), new NumberedExactlyOnceTevent(2), new NumberedExactlyOnceTevent(3));
      PublishInUnitOfWork(new NumberedExactlyOnceTevent(4));
      PublishInUnitOfWork(new NumberedExactlyOnceTevent(5));
      await HandledTeventsGate.AwaitPassedThroughCountEqualToAsync(5, timeout: WaitTimeout.Seconds(30));
      //Disposes the host only when no tessages are in flight, so that a tevent that is delivered again and handled twice is
      //detected.
      await DisposeHostAsync();
   }

   [PCT] public void the_receiver_handles_each_tevent_once_in_the_order_they_were_published() =>
      HandledTeventNumbers.Must().SequenceEqual([1, 2, 3, 4, 5]);

   [PCT] public void the_receiver_observes_each_tevent_once_in_the_order_they_were_published() =>
      ObservedTeventNumbers.Must().SequenceEqual([1, 2, 3, 4, 5]);
}
