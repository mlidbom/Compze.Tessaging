using Compze.Tessaging.IntegrationSpecifications.Transactions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.UnitOfWork;

namespace Compze.Tessaging.IntegrationSpecifications.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

public class When_a_unit_of_work_publishes_while_another_that_published_to_the_same_receiver_is_held_in_its_commit : EndpointHostTestBase
{
   static readonly TimeSpan CommitTimeout = TimeSpan.FromSeconds(15);

   [PCT] public async Task it_commits_while_the_first_is_held_and_both_reach_the_remote_handler()
   {
      var scopes = BackendEndpoint.ServiceLocator.Resolve<IScopeFactory>();
      var firstCommitBlocker = new CommitBlockingPrepareParticipant();
      var firstUnitOfWorkTask = Task.Run(() => scopes.ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(new SampleExactlyOnceTevent());
         firstCommitBlocker.EnlistInAmbientTransaction();
      }));
      await firstCommitBlocker.AwaitBlockedPrepareAsync();

      var secondUnitOfWorkTask = Task.Run(() => scopes.ExecuteUnitOfWorkAsync(async unitOfWork =>
                                     await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(new SampleExactlyOnceTevent())));
      var wasSecondCommittedBeforeFirstRelease = await TryAwaitCompletionWithinAsync(secondUnitOfWorkTask, CommitTimeout);

      firstCommitBlocker.AllowCommit();
      await firstUnitOfWorkTask.WaitAsync(CommitTimeout);
      await secondUnitOfWorkTask.WaitAsync(CommitTimeout);
      await RemoteExactlyOnceTeventHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(2, timeout: WaitTimeout.Seconds(15));

      wasSecondCommittedBeforeFirstRelease.Must().BeTrue();
   }

   static async Task<bool> TryAwaitCompletionWithinAsync(Task task, TimeSpan time)
   {
      try
      {
         await task.WaitAsync(time);
         return true;
      }
      catch(TimeoutException)
      {
         return false;
      }
   }
}
