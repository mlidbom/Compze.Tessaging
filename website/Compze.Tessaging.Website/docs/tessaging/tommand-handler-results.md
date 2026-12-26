# Tommand handler results

A [nontransactional tommand handler](nontransactional-tommand-handlers.md) returns a `TommandHandlerResult`, which contains the
tessages for the inbox to publish and send. `OnGivingUp`, in the [execution policy](tommand-execution-policies.md), returns one too. A
result can contain any number of exactly-once tevents, without a publisher wrapper, and at-least-once tommands, including
exactly-once ones. The inbox issues them in the order in which you pass them. An empty result only completes the original tommand.

The inbox publishes the tevents and sends the tommands through the ordinary publisher and sender, in one short transaction. The same
transaction marks the original tommand as succeeded or failed. So local participating handlers are part of the same commit, and each
tessage to another endpoint gets its normal place in the order of delivery to its receiver. If one of them fails before the commit,
the earlier ones roll back too. See [Delivery guarantees](delivery-guarantees.md).

Until it is committed, a result exists only in the memory of the process. If the process ends before the commit, the handler can run
again. A committed result survives restarts, even if the database's confirmation of the commit was lost. Records that the handler
committed through `ITommandHandlingAttempt.CommitRecord` also survive. See
[Tommand handling attempts](tommand-handling-attempts.md).
