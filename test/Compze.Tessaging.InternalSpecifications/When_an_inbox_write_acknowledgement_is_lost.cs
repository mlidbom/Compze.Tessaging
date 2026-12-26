using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

namespace Compze.Tessaging.InternalSpecifications;

public class When_an_inbox_write_acknowledgement_is_lost
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   [PCT] public Task a_committed_handling_with_a_failed_scope_disposal_releases_the_next_row_without_reclaiming_it() =>
      ExerciseAsync(LostAcknowledgement.Handling);

   [PCT] public Task a_failed_handling_attempt_whose_acknowledgement_is_lost_stops_dispatch_with_its_recorded_history_intact() =>
      ExerciseAsync(LostAcknowledgement.FailedHandlingAttempt);

   [PCT] public Task a_failed_mark_whose_acknowledgement_is_lost_stops_dispatch_with_the_row_marked_failed() =>
      ExerciseAsync(LostAcknowledgement.FailedMark);

   enum LostAcknowledgement { Handling, FailedHandlingAttempt, FailedMark }

   static async Task ExerciseAsync(LostAcknowledgement lostAcknowledgement)
   {
      await using var host = MatrixEndpointHost.Create();
      var head = new PersistentlyFailingTommand();
      var tail = new PersistentlyFailingTommand();
      var declaration = new Receiver(head.Id, lostAcknowledgement == LostAcknowledgement.Handling);
      var endpoint = host.RegisterEndpoint(declaration);
      var resolver = endpoint.ServiceLocator;
      var storage = new AcknowledgementLosingStorage(resolver.Resolve<Inbox.ITessageStorage>(), lostAcknowledgement);
      var runner = resolver.Resolve<ITaskRunner>();
      var administration = resolver.Resolve<AdministrationTeventDispatcher>();
      var map = resolver.Resolve<ITypeMap>();
      var serializer = resolver.Resolve<TessagingSerializer>();
      await using var engine = new Inbox.HandlerExecutionEngine(new NullOpTessagesInFlightTracker(), resolver.Resolve<TessageHandlerExecutor>(),
         resolver.Resolve<TessageHandlerMap>(), resolver.Resolve<OrderingPartitioner>(), resolver.Resolve<IScopeFactory>(), storage, runner,
         RetryPolicy.GiveUpAfter(TimeSpan.Zero), administration, Receiver.Id, resolver.Resolve<InboxClock>());
      await using var inbox = new Inbox(engine, storage, resolver.Resolve<TeventObservationDispatcher>(), administration, runner, map, serializer, resolver.Resolve<FatalFailures>(), resolver.Resolve<EndpointConfiguration>());
      await inbox.OpenAsync(CancellationToken.None);
      inbox.Recover(await inbox.GetUnhandledTessagesAsync(CancellationToken.None));
      inbox.StartHandling();
      var sender = new EndpointId(Guid.NewGuid());
      await ReceiveAsync(head, 1);
      await ReceiveAsync(tail, 2);

      if(lostAcknowledgement == LostAcknowledgement.FailedMark)
      {
         //The mark is already stored, but the operation that marks the tessage failed has not ended, so the administrative retry
         //must wait. After the write has lost its acknowledgement, the mark remains stored for the restart.
         await storage.MarkCommitted.Task.WaitAsync(TestTimeout);
         var retryTask = inbox.RetryAsync(head.Id, CancellationToken.None);
         try { retryTask.IsCompleted.Must().BeFalse(); }
         finally { storage.MarkAcknowledgementLossTrigger.TrySetResult(); }
         try { await retryTask.WaitAsync(TestTimeout); }
         catch(OperationCanceledException) when(retryTask.IsCanceled) {} //The fatal stop cancelled the pending retry.
      }

      if(lostAcknowledgement == LostAcknowledgement.Handling)
      {
         await declaration.BothTommandsCommitted.Task.WaitAsync(TestTimeout);
         declaration.Commits.Must().SequenceEqual([head.Id, tail.Id]);
         storage.Claims.Must().SequenceEqual([head.Id, tail.Id]);
         storage.FailedHandlingAttemptResults.Must().SequenceEqual([false]);
         (await storage.GetUnhandledTessagesAsync(CancellationToken.None)).Must().BeEmpty();
      }
      else
      {
         var fatalFailures = resolver.Resolve<FatalFailures>();
         await fatalFailures.FirstReported.WaitAsync(TestTimeout);
         await inbox.DrainAndStopHandlingAsync(new CancellationToken(canceled: true));
         fatalFailures.Reported.Single().InnerException!.Message.Must().Contain("acknowledgement lost");
         storage.Claims.Must().SequenceEqual([head.Id]);
         declaration.Commits.Must().BeEmpty();
         var backlog = await storage.GetUnhandledTessagesAsync(CancellationToken.None);
         var failedTessages = await inbox.GetFailedTessagesAsync(FailedTessagesQuery.Page(FailedTessagesCursor.First, 10), CancellationToken.None);
         if(lostAcknowledgement == LostAcknowledgement.FailedHandlingAttempt)
         {
            backlog.Select(it => it.TessageId).Must().SequenceEqual([head.Id, tail.Id]);
            backlog[0].FailedHandlingAttempts.Must().Be(1);
            failedTessages.Must().BeEmpty();
         }
         else
         {
            backlog.Select(it => it.TessageId).Must().SequenceEqual([tail.Id]);
            failedTessages.Single().TessageId.Must().Be(head.Id);
            failedTessages.Single().FailedHandlingAttempts.Must().Be(1);
         }
      }
      await administration.StopAsync();
      if(lostAcknowledgement != LostAcknowledgement.Handling)
      {
         var fatalStopException = await host.AwaitFatalStopAsync(endpoint, TestTimeout); //Awaited, so that disposing the host doesn't throw this failure.
         fatalStopException.Flatten().InnerExceptions.Single().InnerException!.Message.Must().Contain("acknowledgement lost");
      }

      Task ReceiveAsync(PersistentlyFailingTommand tommand, long sequence) =>
         inbox.ReceiveAsync([new TransportTessage.Incoming(serializer.SerializeTessage(tommand), map.GetId(tommand.GetType()).CanonicalString,
            tommand.Id, map, serializer, new DeliveryStreamPosition(sender, sequence, sequence - 1))]);
   }

   sealed class Receiver(TessageId head, bool loseHandlingAcknowledgement) : ExactlyOnceEndpointDeclaration<Receiver>, IEndpointIdentity
   {
      public static string Name => "LostInboxReply";
      public static EndpointId Id { get; } = new(Guid.Parse("2ba3a555-240e-4e31-bf76-26e5d69324bf"));
      readonly TessageId _head = head;
      readonly bool _loseHandlingAcknowledgement = loseHandlingAcknowledgement;
      int _headAttempts;
      internal ConcurrentQueue<TessageId> Commits { get; } = new();
      internal TaskCompletionSource BothTommandsCommitted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
      protected override void RegisterComponents(IComponentRegistrar registrar) =>
         registrar.RequireTessagingInternalSpecificationTypeMappings().Register(Scoped.For<PostCommitDisposalFailingComponent>().CreatedBy(() => new PostCommitDisposalFailingComponent()));

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) =>
         handle.ForTommand((PersistentlyFailingTommand tommand, IUnitOfWorkResolver work) =>
         {
            if(tommand.Id == _head && Interlocked.Increment(ref _headAttempts) == 1)
            {
               if(!_loseHandlingAcknowledgement) throw new InvalidOperationException("The first handling attempt failed.");
               work.Resolve<PostCommitDisposalFailingComponent>();
            }
            work.OnCommittedSuccessfully(() =>
            {
               Commits.Enqueue(tommand.Id);
               if(Commits.Count == 2) BothTommandsCommitted.TrySetResult();
            });
            return Task.CompletedTask;
         });
   }

   sealed class PostCommitDisposalFailingComponent : IDisposable
   {
      public void Dispose() => throw new IOException("The handling scope ended after its transaction committed.");
   }

   //The real store performs every write and recovery scan. Only the acknowledgements of two successful writes don't reach the
   //engine. They are lost at points that a timing test of the transport can't hit.
   sealed class AcknowledgementLosingStorage(Inbox.ITessageStorage inner, LostAcknowledgement lostAcknowledgement) : Inbox.ITessageStorage
   {
      readonly Inbox.ITessageStorage _inner = inner;
      readonly LostAcknowledgement _lostAcknowledgement = lostAcknowledgement;
      internal TaskCompletionSource MarkCommitted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
      internal TaskCompletionSource MarkAcknowledgementLossTrigger { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
      internal ConcurrentQueue<TessageId> Claims { get; } = new();
      internal ConcurrentQueue<bool> FailedHandlingAttemptResults { get; } = new();
      public Task<bool> TryClaimForHandlingAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken)
      {
         Claims.Enqueue(tessage.TessageId);
         return _inner.TryClaimForHandlingAsync(tessage, cancellationToken);
      }
      public async Task<bool> TryRecordFailedHandlingAttemptAsync(TransportTessage.Incoming tessage, HandlingFailure failure, TimeSpan failingDuration, CancellationToken cancellationToken)
      {
         var wasRecorded = await _inner.TryRecordFailedHandlingAttemptAsync(tessage, failure, failingDuration, cancellationToken);
         FailedHandlingAttemptResults.Enqueue(wasRecorded);
         if(_lostAcknowledgement == LostAcknowledgement.FailedHandlingAttempt) throw new IOException("Failed handling attempt acknowledgement lost.");
         return wasRecorded;
      }
      public async Task<DateTime> MarkAsFailedAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken)
      {
         var markedAsFailedAt = await _inner.MarkAsFailedAsync(tessage, cancellationToken);
         if(_lostAcknowledgement != LostAcknowledgement.FailedMark) return markedAsFailedAt;
         MarkCommitted.SetResult();
         await MarkAcknowledgementLossTrigger.Task.WaitAsync(TestTimeout, CancellationToken.None);
         throw new IOException("Terminal-mark acknowledgement lost.");
      }
      public Task StartAsync() => _inner.StartAsync();
      public Task<InboxBatch.Admission> SaveIncomingTessagesAsync(IReadOnlyList<TransportTessage.Incoming> tessages) => _inner.SaveIncomingTessagesAsync(tessages);
      public void SaveSelfSentTessage(TransportTessage.Incoming tessage) => _inner.SaveSelfSentTessage(tessage);
      public Task SaveSelfSentTessageAsync(TransportTessage.Incoming tessage) => _inner.SaveSelfSentTessageAsync(tessage);
      public Task DeleteHandledAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken) => _inner.DeleteHandledAsync(tessage, cancellationToken);
      public Task<IReadOnlyList<ITessagingSqlLayer.UnhandledTessage>> GetUnhandledTessagesAsync(CancellationToken cancellationToken) => _inner.GetUnhandledTessagesAsync(cancellationToken);
      public Task<IReadOnlyList<ITessagingSqlLayer.FailedTessage>> GetFailedTessagesAsync(FailedTessagesQuery query, CancellationToken cancellationToken) => _inner.GetFailedTessagesAsync(query, cancellationToken);
      public Task<ITessagingSqlLayer.UnhandledTessage?> TryMarkForRetryAsync(TessageId id, CancellationToken cancellationToken) => _inner.TryMarkForRetryAsync(id, cancellationToken);
   }
}
