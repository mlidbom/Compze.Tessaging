using Compze.Must;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Tessaging.Specifications.BestEffort.DeliveryRelay;
using static Compze.Tessaging.Specifications.BestEffort.Handover.HandoverTopology;

namespace Compze.Tessaging.Specifications.BestEffort.Handover;

public class When_the_newer_instance_of_a_publisher_stops_while_the_older_instance_runs_on : UniversalTestBase
{
   const int MaxDroppedTeventsBeforeDisconnectDetection = 1_000;

   HandoverTopology _topology = null!;
   DeliveryRelay _olderInstanceRelay = null!;
   int _firstTeventNumberAfterDeliveryResumption;

   protected override async Task InitializeAsyncInternal()
   {
      _topology = await HandoverTopology.StartAsync();
      _olderInstanceRelay = await DeliveryRelay.StartAsync(_topology.Subscriber.Address!);
      var olderInstance = await _topology.StartPublisherInstanceAsync();
      await olderInstance.DiscoverSubscriberAsync(_olderInstanceRelay.Address);
      await _topology.OccurrenceRecorder.AwaitAsync(StartNotice);
      _topology.PauseTeventHandling(1);
      await olderInstance.PublishAsync(1);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandlingStarted(1));

      var newerInstance = await _topology.StartPublisherInstanceAsync();
      await newerInstance.DiscoverSubscriberAsync();
      await newerInstance.PublishAsync(2);
      _topology.ResumeTeventHandling(1);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandled(2));
      await _topology.OccurrenceRecorder.AwaitAsync(StartNotice, times: 2);
      await newerInstance.DisposeAsync();

      _firstTeventNumberAfterDeliveryResumption = await PublishUntilHandlingResumesAsync(olderInstance, firstNumber: 3);
      await olderInstance.PublishAsync(_firstTeventNumberAfterDeliveryResumption + 1);
      await _topology.OccurrenceRecorder.AwaitAsync(FormatHandled(_firstTeventNumberAfterDeliveryResumption + 1));
      await _topology.OccurrenceRecorder.AwaitAsync(StartNotice, times: 3);
   }

   async Task<int> PublishUntilHandlingResumesAsync(PublisherInstance instance, int firstNumber)
   {
      for(var number = firstNumber; number < firstNumber + MaxDroppedTeventsBeforeDisconnectDetection; number++)
      {
         var subscriberReply = _olderInstanceRelay.Interrupt(Exchange.BestEffortTevent, ExchangePhase.Reply);
         await instance.PublishAsync(number);
         await subscriberReply.Arrived;
         subscriberReply.Forward();
         if(_topology.OccurrenceRecorder.Occurrences.Contains(FormatHandled(number))) return number;
      }
      throw new TimeoutException($"The subscriber dropped {MaxDroppedTeventsBeforeDisconnectDetection} tevents of the older instance in a row. What happened: {string.Join(", ", _topology.OccurrenceRecorder.Occurrences)}");
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _topology.DisposeAsync();
      await _olderInstanceRelay.DisposeAsync();
   }

   [PCT] public void the_subscriber_handles_the_older_instances_tevents_again() =>
      _topology.OccurrenceRecorder.Occurrences.Must().Satisfy(it => it.Contains(FormatHandled(_firstTeventNumberAfterDeliveryResumption)) && it.Contains(FormatHandled(_firstTeventNumberAfterDeliveryResumption + 1)));

   [PCT] public void the_start_notice_handler_runs_again_though_the_older_instance_sends_no_new_start_notice() =>
      _topology.OccurrenceRecorder.Occurrences.Must().Satisfy(it => it.Count(occurrence => occurrence == StartNotice) == 3);
}
