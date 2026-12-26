# Tommand handling attempts

A tommand handling attempt is one run of a [nontransactional tommand handler](nontransactional-tommand-handlers.md). Add
`ITommandHandlingAttempt` to the handler's parameters if the handler must react to cancellation, store a record of what it does, or
check work that a previous process left unfinished.

- `Id.TommandId` is the same for all attempts. Pass it to an external system that deduplicates requests or stores receipts.
- `Id.Number` starts at one.
- `PreviousAttemptWithoutOutcome` is the id of the previous attempt, if that attempt started but its outcome was never committed. Its
  work may already have taken effect.
- `CancellationToken` is cancelled when the endpoint stops the attempt or when the attempt times out. End all work that the handler
  has started before it returns.
- `CommitRecord` and `CommitRecordAsync` execute a strictly local tommand in a separate unit of work, which has committed when the
  call returns. The record survives a crash that occurs before the handler's result commits.

## Deploying and restarting a worker

The process that runs an endpoint's nontransactional tommands holds an operating-system lock, which doesn't depend on its database
connection. A new process waits until the old one has finished its running attempts, or has exited. So a process that hangs in work
outside the database can delay a handover until it exits. A detached process or a remote job that a handler started can continue even
after that. Check the state of such work in the external system.

After a crash, recovery is automatic if the endpoint restarts with the same folder of tommand runner locks. By default, this is
`Compze/TommandRunners` in the local application data folder of the account that runs the endpoint. To use another folder, call
`ExactlyOnceEndpointBuilder.StoreTommandRunnerLocksIn`.

- **Every process on the machine that may run the endpoint against the same database must use the same folder.**
- **The folder must be persistent.** When you run in a container, specify a folder on a persistent volume, or put the default folder
  on one. Don't delete the folder, or anything in it, while any process may use it.
- **Don't run a restored copy or a cloned machine while the original is still running.** This isn't supported.

A normal stop of the endpoint waits for its handling attempts to end, and records this in the database. You can then move the
endpoint to another machine or folder. Without a normal stop, a start from another machine or folder fails, and the error identifies
the previous owner. Start the endpoint again with the original account and folder, stop it normally, and then move it. If a machine is
permanently lost, first verify in another way that its work outside the database has ended. Only then can an administrator recover the
endpoint.
