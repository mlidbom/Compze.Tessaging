# Nontransactional at-least-once tommand handlers

Use an at-least-once tommand for work that affects something outside the domain database. For example, an operation can ask Git to
delete a worktree, and then report the deletion to the rest of the system.

Declare the tommand as an `IAtLeastOnceTommand`. Send it through `IUnitOfWorkTommandSender`, in the transaction that records the
operation. Like an exactly-once tommand, it is bound to one receiver. The inbox runs it only after the sender has committed, also
when the endpoint sends it to itself.

Register a method and its execution policy in the endpoint that does the work:

```csharp
endpoint.RegisterNonTransactionalAtLeastOnceTommandHandlers(Worktree.RegisterTommandHandlers);

static void RegisterTommandHandlers(INonTransactionalAtLeastOnceTommandHandlerRegistrar registrar) =>
   registrar.ForTommand<DeleteWorktree, IGitWorktrees>(Delete,
      new TommandExecutionPolicy<DeleteWorktree>
      {
         HandlingAttemptTimeout = TimeSpan.FromMinutes(2),
         MaximumConcurrentHandlingAttempts = 4,
         RetryPolicy = RetryPolicy.GiveUpAfter(TimeSpan.FromHours(1)),
         OnGivingUp = (tommand, givingUp) =>
            new TommandHandlerResult(new WorktreeDeletionFailed(tommand.Id, givingUp.Failure.Message))
      });

static TommandHandlerResult Delete(DeleteWorktree tommand, IGitWorktrees worktrees)
{
   worktrees.DeleteIfPresent(tommand.Path);
   return new TommandHandlerResult(new WorktreeDeleted(tommand.Id));
}
```

The registration types are in `Compze.Tessaging.TessageBus.AtLeastOnce`. The built-in `RetryPolicy` is in
`Compze.Tessaging.Endpoints.ExactlyOnce`. An endpoint declaration can override
`RegisterNonTransactionalAtLeastOnceTommandHandlers` instead of calling it on the builder.

The inbox first commits a claim of the tommand, and then calls the method in a new dependency scope. While the method runs, the
inbox holds no transaction, pooled connection, row lock or ordinary handling slot for it. A synchronous method runs on a dedicated
thread. An asynchronous method returns `Task<TommandHandlerResult>`. Meanwhile, the endpoint handles ordinary tessages in their
order. Tommands in the same [ordering partition](ordering-partitions.md) run one at a time, in order.

If a crash occurs after the work is done but before its result commits, the endpoint runs the method again. So make the work safe to
repeat, or use the tommand's id to check in the external system whether it is already done. An exactly-once handler of the result
can send the next step of the operation. See [Tommand handling attempts](tommand-handling-attempts.md) and
[Tommand handler results](tommand-handler-results.md).
