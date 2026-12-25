using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.Threading;
using Compze.Threading.Testing;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.Engine;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using Xunit;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.WithEveryThreadPoolThreadHeld;

public class The_tevent_publishers : Given_a_container_composing_a_LocalTessagingEngine
{
   int _participations;

   int PublishInUnitOfWorkAndCountParticipations() =>
      ExhaustedThreadPool.RunWithTimeoutDump(() =>
      {
         Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new MySpecialGreetingRequestedTevent()));
         return _participations;
      });

   int PublishIndependentlyAndCountParticipations() =>
      ExhaustedThreadPool.RunWithTimeoutDump(() =>
      {
         Container.RootResolver.Resolve<IIndependentTeventPublisher>().Publish(new MySpecialGreetingRequestedTevent());
         return _participations;
      });

   [Collection(nameof(SpecificationsHoldingEveryThreadPoolThread))]
   public class with_a_synchronous_participation_handler : The_tevent_publishers
   {
      public with_a_synchronous_participation_handler() =>
         ComposeContainerWithEngine(engine => engine.RegisterTessageBusHandlers(handle => handle.BestEffortTevents.ForTevent((IMyGreetingTevent.Requested _) => _participations++)));

      [PCT] public void a_synchronous_publish_through_the_unit_of_work_tevent_publisher_runs_the_participation_handler() =>
         PublishInUnitOfWorkAndCountParticipations().Must().Be(1);

      [PCT] public void a_synchronous_publish_through_the_independent_tevent_publisher_runs_the_participation_handler() =>
         PublishIndependentlyAndCountParticipations().Must().Be(1);
   }

   [Collection(nameof(SpecificationsHoldingEveryThreadPoolThread))]
   public class with_a_participation_handler_registered_in_its_asynchronous_form : The_tevent_publishers
   {
      public with_a_participation_handler_registered_in_its_asynchronous_form() =>
         ComposeContainerWithEngine(engine => engine.RegisterTessageBusHandlers(handle => handle.BestEffortTevents.ForTevent(async (IMyGreetingTevent.Requested _) =>
         {
            await Task.Yield();
            _participations++;
         })));

      static string GetRejectionMessage(Action synchronousPublish) => Invoking(synchronousPublish).Must().Throw<InvalidOperationException>().Which.Message;

      [PCT] public void a_synchronous_publish_through_the_unit_of_work_tevent_publisher_fails_saying_to_call_PublishAsync() =>
         GetRejectionMessage(() => PublishInUnitOfWorkAndCountParticipations()).Must().Contain(nameof(IUnitOfWorkTeventPublisher.PublishAsync));

      [PCT] public void a_synchronous_publish_through_the_independent_tevent_publisher_fails_saying_to_call_PublishAsync() =>
         GetRejectionMessage(() => PublishIndependentlyAndCountParticipations()).Must().Contain(nameof(IIndependentTeventPublisher.PublishAsync));
   }
}
