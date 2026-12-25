using Microsoft.Extensions.Time.Testing;
using Compze.Must;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Tessaging.Specifications.BestEffort.DeliveryRelay;
using static Compze.Tessaging.Specifications.BestEffort.Handover.HandoverTopology;

namespace Compze.Tessaging.Specifications.BestEffort.Handover;

public class When_a_publisher_hands_over_to_a_new_instance_while_the_old_instances_connection_neither_delivers_nor_closes : UniversalTestBase
{
   HandoverTopology _topology = null!;
   DeliveryRelay _oldInstanceRelay = null!;
   IReadOnlyCollection<string> _occurrencesBeforeTimeoutExpiry = null!;

   protected override async Task InitializeAsyncInternal()
   {
      var clock = new FakeTimeProvider();
      _topology = await HandoverTopology.StartAsync(clock);
      _oldInstanceRelay = await DeliveryRelay.StartAsync(_topology.Subscriber.Address!);

      var oldInstance = await _topology.StartPublisherInstanceAsync();
      await oldInstance.DiscoverSubscriberAsync(_oldInstanceRelay.Address);
      await _topology.OccurrenceRecorder.AwaitAsync(StartNotice);
      var delayedOldInstanceTevent = _oldInstanceRelay.Interrupt(Exchange.BestEffortTevent, ExchangePhase.Request);
      await oldInstance.PublishAsync(1);
      await delayedOldInstanceTevent.Arrived;

      var newInstance = await _topology.StartPublisherInstanceAsync();
      await using var relay = await DeliveryRelay.StartAsync(_topology.Subscriber.Address!);
      var notice = relay.Interrupt(Exchange.DeliveryStartedOrResumedNotice, ExchangePhase.Reply);
      await newInstance.DiscoverSubscriberAsync(relay.Address);
      await notice.Arrived;
      notice.Forward();
      await newInstance.PublishAsync(2);
      clock.Advance(TimeSpan.FromMilliseconds(9_999));
      _occurrencesBeforeTimeoutExpiry = _topology.OccurrenceRecorder.Occurrences;
      clock.Advance(TimeSpan.FromMilliseconds(1));
      await _topology.OccurrenceRecorder.AwaitAsync(StartNotice, times: 2);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandled(2));

      var oldInstanceTeventReply = _oldInstanceRelay.Interrupt(Exchange.BestEffortTevent, ExchangePhase.Reply);
      delayedOldInstanceTevent.Forward();
      await oldInstanceTeventReply.Arrived;
      oldInstanceTeventReply.Forward();
      await newInstance.PublishAsync(3);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandled(3));
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _topology.DisposeAsync();
      await _oldInstanceRelay.DisposeAsync();
   }

   [PCT] public void the_new_instances_tevent_is_handled_only_after_the_ten_second_handover_timeout() =>
      _occurrencesBeforeTimeoutExpiry.Must().Satisfy(it => !it.Contains(FormatHandlingStarted(2)));

   [PCT] public void the_start_notice_handler_runs_for_the_new_instance_only_after_the_handover_timeout() =>
      _occurrencesBeforeTimeoutExpiry.Count(it => it == StartNotice).Must().Be(1);

   [PCT] public void the_old_instances_tevent_that_its_connection_delivers_after_the_handover_is_never_handled() =>
      _topology.OccurrenceRecorder.Occurrences.Must().Satisfy(it => !it.Contains(FormatHandlingStarted(1)));
}
