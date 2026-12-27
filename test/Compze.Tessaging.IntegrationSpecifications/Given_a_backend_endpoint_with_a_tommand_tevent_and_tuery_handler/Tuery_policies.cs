using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tests.Infrastructure.XUnit;

namespace Compze.Tessaging.IntegrationSpecifications.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

public class Tuery_policies : EndpointHostTestBase
{
   [PCT] public async Task The_same_tuery_can_be_reused_in_parallel_without_issues()
   {
      var tuery = new SampleTuery();

      TueryHandlerThreadGate.Close();

      var tueriesResults = Task.WhenAll(1.Through(5)
                                         .Select(_ => Navigator.GetAsync(tuery)));

      await TueryHandlerThreadGate.AwaitQueueLengthEqualToAsync(5);
      TueryHandlerThreadGate.Open();

      await tueriesResults;
   }
}
