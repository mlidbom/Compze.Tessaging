using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Specifications.Administration.RemovedTypes;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.XUnit;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_a_unit_of_work_publishes_to_two_receivers_more_than_a_numbering_round_can_number : RestartedSenderSpecification
{
   const int PublishedTevents = 250;
   static readonly IReadOnlyList<string> Tevents = [..Enumerable.Range(1, PublishedTevents).Select(it => $"tevent {it}")];

   protected override async Task InitializeAsyncInternal()
   {
      await StartAsync(AvailableTypes.All);
      await Sender.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         await unitOfWork.Resolve<IUnitOfWorkTommandSender>().SendAsync(new NumberedExactlyOnceTommand(1));
         for(var number = 1; number <= PublishedTevents; number++) await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(Number(number));
      });
   }

   [PCT] public async Task the_receiver_of_the_tommand_gets_it_and_then_every_tevent_in_order() =>
      (await Receiver.AwaitNextHandledAsync(PublishedTevents + 1)).Must().SequenceEqual(["tommand 1", ..Tevents]);

   [PCT] public async Task the_other_receiver_gets_every_tevent_in_order() =>
      (await OtherReceiver.AwaitNextHandledAsync(PublishedTevents)).Must().SequenceEqual(Tevents);
}
