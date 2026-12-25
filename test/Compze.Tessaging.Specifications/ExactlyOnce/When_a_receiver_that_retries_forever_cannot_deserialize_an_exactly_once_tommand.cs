using Compze.Must;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_a_receiver_that_retries_forever_cannot_deserialize_an_exactly_once_tommand() : ExactlyOnceSenderAndReceiverSpecification(RetryPolicy.RetryForever)
{
   IReadOnlyList<string> _observedAdministrationTeventKinds = [];
   IReadOnlyList<int> _tommandsHandled = [];

   protected override async Task InitializeAsyncInternal()
   {
      await StartHostAsync();
      await SendAsync(NumberedExactlyOnceTommand.CreateUndeserializable(1));
      await SendAsync(2);
      await AdministrationTeventsGate.AwaitAsync(it => it.Passed >= 2, timeout: WaitTimeout.Seconds(30));
      _observedAdministrationTeventKinds = ObservedAdministrationTeventKinds;
      _tommandsHandled = HandledTommandNumbers;
      await DisposeHostWithoutAwaitingTessagesInFlightAsync();
   }

   [PCT] public void the_receiver_observes_at_least_two_failed_handling_attempts_and_no_other_administration_tevents()
   {
      _observedAdministrationTeventKinds.Count.Must().BeGreaterThanOrEqualTo(2);
      foreach(var kind in _observedAdministrationTeventKinds) kind.Must().Be(nameof(ITessageHandlingAttemptFailed));
   }
   [PCT] public void the_second_tommand_waits_behind_it() => _tommandsHandled.Must().BeEmpty();
}
