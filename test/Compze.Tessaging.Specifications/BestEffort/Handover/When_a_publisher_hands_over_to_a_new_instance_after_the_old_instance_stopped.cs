using System.Diagnostics;
using Compze.Must;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Tessaging.Specifications.BestEffort.Handover.HandoverTopology;

namespace Compze.Tessaging.Specifications.BestEffort.Handover;

public class When_a_publisher_hands_over_to_a_new_instance_after_the_old_instance_stopped : UniversalTestBase
{
   //Much shorter than the ten-second handover timeout, for which the subscriber waits only if the old instance stays connected.
   static readonly TimeSpan MaxStartNoticeDelayAfterDisconnect = TimeSpan.FromSeconds(5);

   HandoverTopology _topology = null!;
   TimeSpan _newInstanceStartNoticeDelay;

   protected override async Task InitializeAsyncInternal()
   {
      _topology = await HandoverTopology.StartAsync();
      var oldInstance = await _topology.StartPublisherInstanceAsync();
      await oldInstance.DiscoverSubscriberAsync();
      await _topology.OccurrenceRecorder.AwaitAsync(StartNotice);
      await oldInstance.PublishAsync(1);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandled(1));
      await oldInstance.DisposeAsync();

      var newInstance = await _topology.StartPublisherInstanceAsync();
      var discoveryStopwatch = Stopwatch.StartNew();
      await newInstance.DiscoverSubscriberAsync();
      await _topology.OccurrenceRecorder.AwaitAsync(StartNotice, times: 2);
      _newInstanceStartNoticeDelay = discoveryStopwatch.Elapsed;
      await newInstance.PublishAsync(2);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandled(2));
   }

   protected override async Task DisposeAsyncInternal() => await _topology.DisposeAsync();

   [PCT] public void the_start_notice_handler_runs_for_the_new_instance_without_waiting_for_the_handover_timeout() =>
      _newInstanceStartNoticeDelay.Must().BeLessThan(MaxStartNoticeDelayAfterDisconnect);

   [PCT] public void the_subscriber_handles_the_old_instances_tevent_and_then_the_new_instances() =>
      _topology.OccurrenceRecorder.Occurrences.Must().Satisfy(it => it.IndexOf(FormatHandled(1)) < it.IndexOf(FormatHandlingStarted(2)));
}
