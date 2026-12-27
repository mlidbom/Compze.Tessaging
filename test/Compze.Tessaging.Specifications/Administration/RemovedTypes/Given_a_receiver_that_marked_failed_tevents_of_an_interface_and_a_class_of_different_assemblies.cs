using Compze.Abstractions;
using Compze.Internals.Contracts;
using Compze.Must;
using Compze.Tessaging.Administration;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.AbstractionsOnlyTapi;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public class Given_a_receiver_that_marked_failed_tevents_of_an_interface_and_a_class_of_different_assemblies : RestartedReceiverSpecification
{
   readonly RegularArrived _teventInInterfaceWrapper = new() { Name = "Ada" };
   readonly RegularArrived _teventInClassWrapper = new() { Name = "Grace" };
   IReadOnlyList<FailedTessageResource> _failedTessagesBeforeRestart = null!;
   IReadOnlyList<FailedTessageResource> _failedTessagesAfterRestart = null!;
   readonly List<ITessageMarkedFailed> _marksObservedOnRestart = [];

   protected override async Task InitializeAsyncInternal()
   {
      await StartWithSenderAsync();
      await PublishAsync(new PublisherTevent<IGuestTevent.Arrived>(_teventInInterfaceWrapper));
      await PublishAsync(_teventInClassWrapper);
      for(var tevent = 0; tevent < 2; tevent++) await AwaitNextNewFailureMarkAsync();
      _failedTessagesBeforeRestart = await ListFailedTessagesAsync();
   }

   async Task RestartReceiverAndListAsync(AvailableTypes types)
   {
      await RestartReceiverAsync(types);
      for(var tevent = 0; tevent < 2; tevent++) _marksObservedOnRestart.Add(await AwaitNextFailureMarkAsync());
      _failedTessagesAfterRestart = await ListFailedTessagesAsync();
   }

   [PCT] public void both_have_a_retry() => _failedTessagesBeforeRestart.Count(it => it.Retry != null).Must().Be(2);

   public class when_it_is_restarted_without_the_interface : Given_a_receiver_that_marked_failed_tevents_of_an_interface_and_a_class_of_different_assemblies
   {
      FailedTessagesPage<RegularArrived> _typedPage = null!;
      Option<FailedTessageResource<RegularArrived>> _lookupByIdAndType = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await RestartReceiverAndListAsync(AvailableTypes.Specifications);
         _typedPage = await Administration.GetAsync(EndpointAdministration.FailedTessagesOf<RegularArrived>());
         _lookupByIdAndType = await Administration.GetAsync(EndpointAdministration.FailedTessageWithId<RegularArrived>(_teventInInterfaceWrapper.Id));
      }

      [PCT] public void both_are_listed_under_the_type_names_they_had() => _failedTessagesAfterRestart.Select(it => it.TessageTypeName).Must().SequenceEqual(_failedTessagesBeforeRestart.Select(it => it.TessageTypeName));
      [PCT] public void only_the_tevent_in_the_wrapper_of_its_class_has_a_retry() => _failedTessagesAfterRestart.Where(it => it.Retry != null).Select(it => it.Id).Must().SequenceEqual([_teventInClassWrapper.Id]);
      [PCT] public void only_the_mark_of_the_tevent_in_the_wrapper_of_its_class_has_its_tevent() =>
         _marksObservedOnRestart.OfType<ITessageMarkedFailed<RegularArrived>>().Select(it => it.TessageId).Must().SequenceEqual([_teventInClassWrapper.Id]);
      [PCT] public void only_the_tevent_in_the_wrapper_of_its_class_is_listed_by_type() => _typedPage.FailedTessages.Select(it => it.Id).Must().SequenceEqual([_teventInClassWrapper.Id]);
      [PCT] public void the_tevent_in_the_wrapper_of_the_interface_is_not_found_by_id_and_type() => _lookupByIdAndType.Must().BeExactType<Option<FailedTessageResource<RegularArrived>>.None>();
   }

   public class when_it_is_restarted_without_the_class : Given_a_receiver_that_marked_failed_tevents_of_an_interface_and_a_class_of_different_assemblies
   {
      Exception _retryFailure = null!;
      IReadOnlyList<FailedTessageResource> _failedTessagesAfterRetry = null!;
      FailedTessagesPage<IGuestTevent.Arrived> _typedPage = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await RestartReceiverAndListAsync(AvailableTypes.Tapi);
         _typedPage = await Administration.GetAsync(EndpointAdministration.FailedTessagesOf<IGuestTevent.Arrived>());
         _retryFailure = (await InvokingAsync(() => Administration.PostAsync(_failedTessagesBeforeRestart[0].Retry._assert().NotNull())).Must().ThrowAsync<InvalidOperationException>()).Which;
         _failedTessagesAfterRetry = await ListFailedTessagesAsync();
      }

      [PCT] public void both_are_listed_under_the_type_names_they_had() => _failedTessagesAfterRestart.Select(it => it.TessageTypeName).Must().SequenceEqual(_failedTessagesBeforeRestart.Select(it => it.TessageTypeName));
      [PCT] public void neither_has_a_retry() => _failedTessagesAfterRestart.Count(it => it.Retry != null).Must().Be(0);
      [PCT] public void neither_mark_has_its_tevent() => _marksObservedOnRestart.OfType<ITessageMarkedFailed<ITessage>>().Must().BeEmpty();
      [PCT] public void neither_is_listed_by_type() => _typedPage.FailedTessages.Must().BeEmpty();
      [PCT] public void posting_the_retry_that_the_tevent_in_the_wrapper_of_the_interface_had_fails_naming_the_tevent() => _retryFailure.Message.Must().Contain(_teventInInterfaceWrapper.Id.ToString());
      [PCT] public void both_are_still_marked_failed_after_that() => _failedTessagesAfterRetry.Select(it => it.Id).Must().SequenceEqual([_teventInInterfaceWrapper.Id, _teventInClassWrapper.Id]);
   }
}
