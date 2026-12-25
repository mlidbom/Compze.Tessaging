using System.Transactions;
using Compze.Internals.TransactionsBX.Testing;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Must;
using Compze.Tessaging.Typermedia;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.IntegrationSpecifications.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

public class Tevent_observation_tests : EndpointHostTestBase
{
   [PCT] public async Task Observer_on_the_publishing_endpoint_fires_when_a_tevent_is_published_locally()
   {
      await Navigator.PostAsync(ReceivePaymentTommand.Create());

      await BackendExactlyOnceTeventObserverThreadGate.AwaitPassedThroughCountEqualToAsync(1);
   }

   [PCT] public void Observer_on_the_publishing_endpoint_does_not_observe_tevents_published_in_a_transaction_that_rolls_back()
   {
      ReceivePaymentTommandHandlerThreadGate.SetPostPassThroughAction(_ => Transaction.Current!.FailOnPrepare(new Exception("50A21F9C-8E0E-4E36-83AF-C2A6DE7B0980")));

      Invoking(() => Navigator.Post(ReceivePaymentTommand.Create()))
                    .Must().Throw<TessageOutcomeUnknownException>();

      //Deterministic without any waiting: a tevent is queued for its observers only when its publishing unit of work commits,
      //and every server-side retry of the tommand's transaction rolled back - no attempt's publish was ever a committed fact.
      BackendExactlyOnceTeventObserverThreadGate.Passed.Must().Be(0);
   }

   [PCT] public async Task Observer_on_a_remote_endpoint_fires_when_the_exactly_once_tevent_arrives_even_while_its_transactional_handler_has_not_executed()
   {
      RemoteExactlyOnceTeventHandlerThreadGate.Close();

      await Navigator.PostAsync(ReceivePaymentTommand.Create());

      await RemoteExactlyOnceTeventObserverThreadGate.AwaitPassedThroughCountEqualToAsync(1);
      RemoteExactlyOnceTeventHandlerThreadGate.Passed.Must().Be(0);
   }

   [PCT] public async Task Observer_on_a_remote_endpoint_fires_when_a_best_effort_tevent_arrives()
   {
      PublishBackendBestEffortTeventInTransaction(sequenceNumber: 1);

      await RemoteBestEffortTeventObserverThreadGate.AwaitPassedThroughCountEqualToAsync(1);
   }
}
