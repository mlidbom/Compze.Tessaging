using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tests.AbstractionsOnlyTapi;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public class When_a_sender_is_restarted_without_the_type_of_a_tevent_but_with_that_of_its_publisher_wrapper : RestartedSenderSpecification
{
   protected override async Task InitializeAsyncInternal()
   {
      await StartAsync(AvailableTypes.All);
      await Receiver.StopAsync();
      await PublishAsync(new PublisherTevent<IGuestTevent.Arrived>(new RegularArrived { Name = "Ada" }));
      await StartAsync(AvailableTypes.Tapi);
      await PublishAsync(Guest("Grace"));
   }

   [PCT] public async Task it_sends_the_tevent_and_what_follows_it() => (await Receiver.AwaitNextHandledAsync(2)).Must().SequenceEqual(["Ada", "Grace"]);
}
