using Compze.Internals.Contracts;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._private.Transport;
using Compze.UnitOfWork;
using Compze.Tessaging.TessageBus._internal.AtLeastOnce;

namespace Compze.Tessaging.TessageBus._private.AtLeastOnce;

sealed class TommandExecutionJournal(ITessagingSqlLayer.IInboxSqlLayer sql, TommandRunnerOwnership ownership, IScopeFactory scopes, TessagingSerializer serializer)
{
   readonly ITessagingSqlLayer.IInboxSqlLayer _sql = sql;
   readonly TommandRunnerOwnership _ownership = ownership;
   readonly IScopeFactory _scopes = scopes;
   readonly TessagingSerializer _serializer = serializer;
   internal sealed class Claim(AttemptState state, int? previousAttemptWithoutOutcome)
   {
      internal AttemptState State { get; } = state;
      internal int? PreviousAttemptWithoutOutcome { get; } = previousAttemptWithoutOutcome;
   }

   ///<returns>Null if the tommand is no longer unhandled. A claim in phase <see cref="Phase.AwaitingPolicy"/> or <see cref="Phase.Retry"/><br/>
   /// grants no handling attempt, and only contains the stored state.</returns>
   internal async Task<Claim?> ClaimAsync(TessageId id, DateTime now, CancellationToken stopping)
   {
      Claim? granted = null;
      try
      {
         return await _scopes.ExecuteUnitOfWorkAsync<Claim?>(async _ =>
         {
            if(!await LockUnhandledAsync(id, stopping).caf()) return null;
            var previous = await ReadAsync(id, stopping).caf();
            if(previous is { Phase: Phase.AwaitingPolicy } || previous is { Phase: Phase.Retry, RetryDueUtc: {} due } && due > now)
               return new Claim(previous, null);

            State.Assert(previous is not { Phase: Phase.Started } || previous.Generation != _ownership.Generation,
                         $"This tommand runner generation has already started attempt {previous!.Number} of tommand {id}. Another attempt cannot start while that attempt might still be running.");
            var started = AttemptState.Start(_ownership.Generation, previous);
            await _sql.WriteAttemptAsync(id, started, stopping).caf();
            return granted = new Claim(started, previous?.Phase == Phase.Started ? previous.Number : null);
         }).caf();
      }
      catch(Exception) when(granted != null)
      {
         if(await HasCommittedAsync(id, granted.State).caf()) return granted;
         throw;
      }
   }

   internal Task RecordFailureAsync(TessageId id, AttemptState startedAttempt, AttemptState failed) =>
      TransitionAsync(id, startedAttempt, failed, _ => Task.CompletedTask);

   internal Task RetryAsync(TessageId id, AttemptState failed, AttemptState retry) =>
      TransitionAsync(id, failed, retry, _ => Task.CompletedTask);

   internal Task CompleteAsync(TransportTessage.Incoming input, AttemptState expected, TommandHandlerResult result, DateTime? markedFailedUtc)
   {
      var outputs = new ReturnedTessages(result, _serializer);
      return TransitionAsync(input.TessageId, expected, null, async scope =>
      {
         await outputs.PublishAndSendAsync(scope).caf();
         var count = markedFailedUtc is {} utc
            ? await _sql.MarkAsFailedAsync(input.TessageId, input.TessageTypeId, null, utc, CancellationToken.None).caf()
            : await _sql.DeleteHandledAsync(input.TessageId, CancellationToken.None).caf();
         State.Assert(count == 1);
      });
   }

   async Task TransitionAsync(TessageId id, AttemptState expected, AttemptState? next, Func<IUnitOfWorkResolver, Task> work)
   {
      for(var attempt = 1; ; attempt++)
      {
         try
         {
            await _scopes.ExecuteUnitOfWorkAsync(async scope =>
            {
               State.Assert(await LockUnhandledAsync(id, CancellationToken.None).caf());
               var current = await ReadAsync(id, CancellationToken.None).caf();
               State.Assert(expected.IsSameTransitionAs(current), $"Tommand {id} no longer has attempt {expected.Number} in phase {expected.Phase}.");
               await work(scope).caf();
               if(next != null) await _sql.WriteAttemptAsync(id, next, CancellationToken.None).caf();
            }).caf();
            return;
         }
         catch(Exception)
         {
            if(await HasCommittedAsync(id, next).caf()) return;
            if(attempt == 2) throw;
         }
      }
   }

   Task<bool> HasCommittedAsync(TessageId id, AttemptState? next) =>
      _scopes.ExecuteUnitOfWorkAsync(async _ =>
      {
         if(!await LockUnhandledAsync(id, CancellationToken.None).caf()) return next == null;
         return next != null && next.IsSameTransitionAs(await ReadAsync(id, CancellationToken.None).caf());
      });

   async Task<bool> LockUnhandledAsync(TessageId id, CancellationToken token)
   {
      await _ownership.AssertCurrentInTransactionAsync(token).caf();
      return await _sql.TryClaimForHandlingAsync(id, token).caf();
   }

   Task<AttemptState?> ReadAsync(TessageId id, CancellationToken token) => _sql.ReadAttemptAsync(id, token);
}
