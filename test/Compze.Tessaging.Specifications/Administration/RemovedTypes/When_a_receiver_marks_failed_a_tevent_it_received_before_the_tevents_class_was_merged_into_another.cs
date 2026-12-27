using Compze.Must;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public class When_a_receiver_marks_failed_a_tevent_it_received_before_the_tevents_class_was_merged_into_another : RestartedReceiverSpecification
{
   readonly PatronArrived _tevent = new() { Name = "Ada" };
   RetryPolicy _retryPolicy = RetryPolicy.RetryForever;
   FailedTessagesPage<RegularArrived> _typedPage = null!;

   protected override RetryPolicy ReceiverRetryPolicy => _retryPolicy;

   protected override async Task InitializeAsyncInternal()
   {
      await StartWithSenderAsync();
      await PublishAsync(_tevent);
      await AwaitNextFailedHandlingAttemptAsync();

      _retryPolicy = RetryPolicy.GiveUpAfter(TimeSpan.Zero);
      await RestartReceiverAsync(MergedTeventMappings.BuildMerged());
      await AwaitNextNewFailureMarkAsync();
      _typedPage = await Administration.GetAsync(EndpointAdministration.FailedTessagesOf<RegularArrived>());
   }

   [PCT] public void the_receiver_lists_it_by_the_class_it_was_merged_into() => _typedPage.FailedTessages.Select(it => it.Tessage.Name).Must().SequenceEqual(["Ada"]);
}
