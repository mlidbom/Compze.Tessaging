using Compze.Must;
using Compze.Tessaging.Specifications.BestEffort;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public class When_an_endpoint_answers_discovery_only_once_it_is_registered_no_more : CallerSpecification
{
   [PCTForEachCaller] public async Task a_waiting_call_does_not_go_to_it_but_to_its_next_process()
   {
      var call = Navigator.GetAsync(new NumberTuery());
      await Clock.AwaitTimedWaitAsync(HandlerTimeout);

      var server = await StartServerInstanceAsync();
      var relay = await DeliveryRelay.StartAsync(server.Endpoint.Address!);
      Disposables.Add(relay);
      var advertisementReply = relay.Interrupt(DeliveryRelay.Exchange.Advertisement, DeliveryRelay.ExchangePhase.Reply);
      Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, relay.Address);
      await ReconcileUntilCompletedAsync(advertisementReply.Arrived);

      Discovery.Registry.RetractEndpointAddress(ServerDeclaration.Id, relay.Address);
      advertisementReply.Forward();
      var passes = 0;
      await ReconcileUntilAsync(() => ++passes == 5 || call.IsCompleted);
      AssertStillWaiting(call);

      var successor = await StartServerInstanceAsync();
      Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, successor.Endpoint.Address!);
      await ReconcileUntilCompletedAsync(call);
      (await call).Value.Must().Be(1);
      successor.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
      server.Executed.Must().BeEmpty();
   }
}
