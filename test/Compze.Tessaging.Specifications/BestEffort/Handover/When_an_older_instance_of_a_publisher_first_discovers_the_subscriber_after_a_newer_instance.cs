using Compze.Must;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Tessaging.Specifications.BestEffort.DeliveryRelay;
using static Compze.Tessaging.Specifications.BestEffort.Handover.HandoverTopology;

namespace Compze.Tessaging.Specifications.BestEffort.Handover;

public class When_an_older_instance_of_a_publisher_first_discovers_the_subscriber_after_a_newer_instance : UniversalTestBase
{
   HandoverTopology _topology = null!;
   DeliveryRelay _olderInstanceRelay = null!;

   protected override async Task InitializeAsyncInternal()
   {
      _topology = await HandoverTopology.StartAsync();
      _olderInstanceRelay = await DeliveryRelay.StartAsync(_topology.Subscriber.Address!);
      var olderInstance = await _topology.StartPublisherInstanceAsync();
      var newerInstance = await _topology.StartPublisherInstanceAsync();

      await newerInstance.DiscoverSubscriberAsync();
      await _topology.OccurrenceRecorder.AwaitAsync(StartNotice);
      await newerInstance.PublishAsync(1);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandled(1));

      var olderInstanceStartNoticeReply = _olderInstanceRelay.Interrupt(Exchange.DeliveryStartedOrResumedNotice, ExchangePhase.Reply);
      await olderInstance.DiscoverSubscriberAsync(_olderInstanceRelay.Address);
      await olderInstanceStartNoticeReply.Arrived;
      olderInstanceStartNoticeReply.Forward();
      var olderInstanceTeventReply = _olderInstanceRelay.Interrupt(Exchange.BestEffortTevent, ExchangePhase.Reply);
      await olderInstance.PublishAsync(2);
      await olderInstanceTeventReply.Arrived;
      olderInstanceTeventReply.Forward();

      await newerInstance.PublishAsync(3);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandled(3));
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _topology.DisposeAsync();
      await _olderInstanceRelay.DisposeAsync();
   }

   [PCT] public void the_older_instances_tevent_is_never_handled() =>
      _topology.OccurrenceRecorder.Occurrences.Must().Satisfy(it => !it.Contains(FormatHandlingStarted(2)));

   [PCT] public void the_newer_instances_tevents_are_handled_before_and_after_it() =>
      _topology.OccurrenceRecorder.Occurrences.Must().Satisfy(it => it.Contains(FormatHandled(1)) && it.Contains(FormatHandled(3)));

   [PCT] public void the_start_notice_handler_runs_for_the_newer_instance_alone() =>
      _topology.OccurrenceRecorder.Occurrences.Must().Satisfy(it => it.Count(occurrence => occurrence == StartNotice) == 1);
}
