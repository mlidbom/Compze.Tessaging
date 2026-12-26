using System.Collections.Concurrent;
using System.Transactions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.Transport;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

namespace Compze.Tessaging.InternalSpecifications;

public partial class When_forced_stop_races_an_inbox_failure
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   [PCT] public Task a_stop_before_the_failed_handling_attempt_write_preserves_the_previous_history_and_recovery_order() => RunAsync(stopBeforeRecording: true);
   [PCT] public Task a_stop_before_the_terminal_marks_turn_preserves_the_failed_handling_attempt_and_recovery_order() => RunAsync(stopBeforeRecording: false);

   [PCT] public async Task a_handling_commit_whose_acknowledgement_was_lost_cannot_acquire_a_failed_handling_attempt_or_terminal_mark()
   {
      await using var host = MatrixEndpointHost.Create();
      var endpoint = host.RegisterEndpoint(new Receiver());
      var sql = endpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      await sql.InitAsync();
      var tommand = new PersistentlyFailingTommand();
      await AdmitAsync(endpoint, sql, tommand, new EndpointId(Guid.NewGuid()), 1);
      (await sql.DeleteHandledAsync(tommand.Id, CancellationToken.None)).Must().Be(1);

      (await sql.RecordFailedHandlingAttemptAsync(tommand.Id, "", "Commit acknowledgement lost", nameof(IOException), TimeSpan.Zero, CancellationToken.None)).Must().Be(0);
      (await sql.MarkAsFailedAsync(tommand.Id, endpoint.ServiceLocator.Resolve<ITypeMap>().GetId(tommand.GetType()), null, DateTime.UtcNow, CancellationToken.None)).Must().Be(0);
      (await sql.GetUnhandledTessagesAsync(CancellationToken.None)).Must().BeEmpty();
   }

   [PCT] public async Task recovery_waits_for_an_uncertain_failure_write_and_reads_only_the_committed_state()
   {
      await using var host = MatrixEndpointHost.Create();
      var endpoint = host.RegisterEndpoint(new Receiver());
      var sql = endpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      var storage = endpoint.ServiceLocator.Resolve<Inbox.ITessageStorage>();
      await sql.InitAsync();
      var tommand = new PersistentlyFailingTommand();
      await AdmitAsync(endpoint, sql, tommand, new EndpointId(Guid.NewGuid()), 1);
      var failedAt = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
      await WriteFailureAndAssertRecoveryAsync(commit: false, markFailed: true);
      await WriteFailureAndAssertRecoveryAsync(commit: true, markFailed: false);
      await WriteFailureAndAssertRecoveryAsync(commit: true, markFailed: true);

      async Task WriteFailureAndAssertRecoveryAsync(bool commit, bool markFailed)
      {
         var writeCompleted = NewSignal();
         var decisionTrigger = NewSignal();
         var writerTask = Task.Run(async () =>
         {
            using var transaction = new TransactionScope(TransactionScopeOption.RequiresNew,
               new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
            (await sql.RecordFailedHandlingAttemptAsync(tommand.Id, "", "Failed handling attempt", nameof(InvalidOperationException), TimeSpan.Zero, CancellationToken.None)).Must().Be(1);
            if(markFailed) (await sql.MarkAsFailedAsync(tommand.Id, endpoint.ServiceLocator.Resolve<ITypeMap>().GetId(tommand.GetType()), null, failedAt, CancellationToken.None)).Must().Be(1);
            writeCompleted.SetResult();
            await decisionTrigger.Task.WaitAsync(TestTimeout);
            if(commit) transaction.Complete();
         });
         await writeCompleted.Task.WaitAsync(TestTimeout);
         var readStarted = NewSignal();
         var readTask = Task.Run(() =>
         {
            readStarted.SetResult();
            return storage.GetUnhandledTessagesAsync(CancellationToken.None);
         });
         try
         {
            await readStarted.Task.WaitAsync(TestTimeout);
            (await readTask.TryAwaitCompletionWithinAsync(TimeSpan.FromMilliseconds(100))).Must().BeFalse();
         }
         finally { decisionTrigger.TrySetResult(); }
         await writerTask.WaitAsync(TestTimeout);
         var backlog = await readTask.WaitAsync(TestTimeout);
         if(commit && markFailed) backlog.Must().BeEmpty();
         else backlog.Single().FailedHandlingAttempts.Must().Be(commit ? 1 : 0);
      }
   }

   [PCT] public async Task a_writer_that_locks_the_recovered_head_after_the_scan_cannot_make_handling_skip_it()
   {
      await using var host = MatrixEndpointHost.Create();
      var endpoint = host.RegisterEndpoint(new Receiver());
      var sql = endpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      await sql.InitAsync();
      var head = new PersistentlyFailingTommand();
      await AdmitAsync(endpoint, sql, head, new EndpointId(Guid.NewGuid()), 1);
      (await sql.GetUnhandledTessagesAsync(CancellationToken.None)).Single().TessageId.Must().Be(head.Id);

      var lockTaken = NewSignal();
      var rollbackTrigger = NewSignal();
      var rollbackWriterTask = Task.Run(async () =>
      {
         using var rolledBackTransaction = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
         (await sql.RecordFailedHandlingAttemptAsync(head.Id, "", "Failed handling attempt", nameof(IOException), TimeSpan.Zero, CancellationToken.None)).Must().Be(1);
         lockTaken.SetResult();
         await rollbackTrigger.Task.WaitAsync(TestTimeout);
      });
      await lockTaken.Task.WaitAsync(TestTimeout);
      var claimStarted = NewSignal();
      var claimTask = Task.Run(async () =>
      {
         using var handlingTransaction = new TransactionScope(TransactionScopeOption.RequiresNew,
            new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
         claimStarted.SetResult();
         return await sql.TryClaimForHandlingAsync(head.Id, CancellationToken.None);
      });
      try
      {
         await claimStarted.Task.WaitAsync(TestTimeout);
         (await claimTask.TryAwaitCompletionWithinAsync(TimeSpan.FromMilliseconds(100))).Must().BeFalse();
      }
      finally { rollbackTrigger.TrySetResult(); }
      await rollbackWriterTask.WaitAsync(TestTimeout);
      (await claimTask.WaitAsync(TestTimeout)).Must().BeTrue();
   }

   static async Task RunAsync(bool stopBeforeRecording)
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      await using var host = MatrixEndpointHost.Create(root);
      using var exceptionReadRelease = new ManualResetEventSlim();
      var exceptionReadStarted = NewSignal();
      var receiver = new Receiver();
      var endpoint = host.RegisterEndpoint(receiver);
      var first = new PersistentlyFailingTommand();
      var second = new PersistentlyFailingTommand();
      //Two admitted rows from the same sender. The recovery scan must enqueue the second behind the first.
      var sql = endpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      await sql.InitAsync();
      var sender = new EndpointId(Guid.NewGuid());
      await AdmitAsync(endpoint, sql, first, sender, 1);
      await AdmitAsync(endpoint, sql, second, sender, 2);
      receiver.Failure = stopBeforeRecording ? new BlockingMessageException(exceptionReadStarted, exceptionReadRelease) : new InvalidOperationException("Failed handling attempt");
      await host.StartAsync();
      var token = await receiver.Entered.Task.WaitAsync(TestTimeout);
      var handlingCancelled = NewSignal();
      using var cancellationRegistration = token.Register(() => handlingCancelled.TrySetResult());
      var retryCompletionTrigger = NewSignal();
      Task retryTask = Task.CompletedTask;
      try
      {
         if(!stopBeforeRecording)
         {
            //While an administrative retry runs, the inbox can't mark any tessage failed. The real engine is used here to keep a
            //retry running throughout the failed handling attempt, so that the result doesn't depend on which database or
            //observer thread is scheduled first.
            var retryStarted = NewSignal();
            retryTask = endpoint.ServiceLocator.Resolve<Inbox.HandlerExecutionEngine>().RetryExclusivelyAsync(TessageId.New(), _ =>
            {
               retryStarted.SetResult();
               return retryCompletionTrigger.Task;
            }, CancellationToken.None);
            await retryStarted.Task.WaitAsync(TestTimeout);
         }
         receiver.Release.TrySetResult();
         await (stopBeforeRecording ? exceptionReadStarted.Task : receiver.Recorded.Task).WaitAsync(TestTimeout);
         var stopTask = endpoint.StopAsync(new CancellationToken(canceled: true));
         await handlingCancelled.Task.WaitAsync(TestTimeout);
         exceptionReadRelease.Set();
         retryCompletionTrigger.TrySetResult();
         await stopTask.WaitAsync(TestTimeout);
      }
      finally
      {
         receiver.Release.TrySetResult();
         exceptionReadRelease.Set();
         retryCompletionTrigger.TrySetResult();
         await retryTask.WaitAsync(TestTimeout);
      }

      var rows = await sql.GetUnhandledTessagesAsync(CancellationToken.None);
      rows.Select(row => row.TessageId).Must().SequenceEqual([first.Id, second.Id]);
      rows[0].FailedHandlingAttempts.Must().Be(stopBeforeRecording ? 0 : 1);
      (await sql.GetFailedTessagesAsync(FailedTessagesQuery.Page(FailedTessagesCursor.First, 10), CancellationToken.None)).Must().BeEmpty();
      await host.DisposeWithoutAwaitingTessagesInFlightAsync();

      await using var successorHost = MatrixEndpointHost.Create(root);
      var successorReceiver = new Receiver();
      successorHost.RegisterEndpoint(successorReceiver);
      await successorHost.StartAsync();
      await successorReceiver.BothTessagesHandled.Task.WaitAsync(TestTimeout);
      successorReceiver.Handled.Must().SequenceEqual([first.Id, second.Id]);

   }

   static async Task AdmitAsync(ExactlyOnceEndpoint endpoint, ITessagingSqlLayer.IInboxSqlLayer sql,
                                PersistentlyFailingTommand tommand, EndpointId sender, long sequence)
   {
      var body = endpoint.ServiceLocator.Resolve<TessagingSerializer>().SerializeTessage(tommand);
      var type = endpoint.ServiceLocator.Resolve<ITypeMap>().GetId(tommand.GetType());
      var position = new DeliveryStreamPosition(sender, sequence, sequence - 1);
      var batch = new InboxBatch([(tommand.Id, type, body, position)]);
      (await sql.AdmitAsync(batch)).NewTessages.Must().Be(1);
   }

   sealed class BlockingMessageException(TaskCompletionSource readStarted, ManualResetEventSlim release) : Exception
   {
      readonly TaskCompletionSource _readStarted = readStarted;
      readonly ManualResetEventSlim _release = release;

      public override string Message
      {
         get
         {
            _readStarted.TrySetResult();
            if(!_release.Wait(TestTimeout)) throw new TimeoutException("Timed out reading the failed handling attempt.");
            return "Failed before the stop.";
         }
      }
   }

   static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

   sealed class Receiver : ExactlyOnceEndpointDeclaration<Receiver>, IEndpointIdentity
   {
      public static string Name => "StopRacingInboxFailure";
      public static EndpointId Id { get; } = new(Guid.Parse("3530c788-f5fb-4bdb-906b-a89d1bf18f9e"));
      internal Exception? Failure { get; set; }
      internal TaskCompletionSource<CancellationToken> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
      internal TaskCompletionSource Release { get; } = NewSignal();
      internal TaskCompletionSource Recorded { get; } = NewSignal();
      internal ConcurrentQueue<TessageId> Handled { get; } = new();
      internal TaskCompletionSource BothTessagesHandled { get; } = NewSignal();
      protected override RetryPolicy RetryPolicy => RetryPolicy.GiveUpAfter(TimeSpan.Zero);
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) =>
         handle.ForTommand(async (PersistentlyFailingTommand tommand, IUnitOfWorkResolver work, CancellationToken token) =>
         {
            if(Failure is {} failure)
            {
               Entered.TrySetResult(token);
               await Release.Task.WaitAsync(TestTimeout, CancellationToken.None);
               throw failure;
            }
            work.OnCommittedSuccessfully(() =>
            {
               Handled.Enqueue(tommand.Id);
               if(Handled.Count == 2) BothTessagesHandled.TrySetResult();
            });
         });
      protected override void ObserveAdministrationTevents(IAdministrationTeventObservationRegistrar observe) =>
         observe.ForTevent((ITessageHandlingAttemptFailed _, IScopeResolver _) => { Recorded.TrySetResult(); return Task.CompletedTask; });
   }
}
