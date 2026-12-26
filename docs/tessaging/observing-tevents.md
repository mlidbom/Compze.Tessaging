# Observing tevents

A handler participates in the change that published its tevent: it runs within the publisher's transaction, and if it
fails, the publish fails. Many reactions should do neither, such as refreshing a view, updating a read model or sending a
notification. The change shouldn't wait for them, nor fail because of them. Use an *observer* for such a reaction. An
observer gets tevents after they have been committed, and runs outside every transaction.

## What an observer can rely on

- **Committed tevents only.** A tevent is queued for its observers when the unit of work that published it commits. If the
  unit of work rolls back, the tevent is never observed.
- **Separate threads.** Observers don't run on the publisher's thread. A slow observer never delays the publisher, and the
  publisher never gets an observer's exception.
- **In order.** Each observer has its own queue, and gets tevents in the order they were committed. A slow
  observer delays only itself.
- **Once.** An observer never gets the same tevent twice.
- **No transaction.** Each call runs in a new scope of the container, without a transaction.
- **Failures are reported, not retried.** If an observer throws, the exception is logged as an error, and the observer
  continues with its next tevent. In an endpoint, [disposal](endpoints.md#when-a-stop-times-out-or-fails) also throws the
  exception.

For a tevent that arrives from another endpoint, the order in which observers and handlers run is not defined.

## Composed observers

Declare observers that live as long as the container next to the handlers, with `ObserveTevents`:

[!code-csharp[](observing-tevents.cs#composed_observers)]

`ForTeventsPerUnitOfWork` gets all tevents of a committed unit of work in one list, in the order they were
published. Use it when each call is expensive, such as refreshing a view or writing a read model to a database. The list is
never empty. A tevent from another endpoint comes in a list of its own, even if other tevents were published in the same unit
of work.

An observer can have up to two more parameters, which are resolved from its scope.

## Dynamic observers

Some observers are created and ended while the application runs, such as one for each open view. Create them with
`IDynamicTeventObservers`. It returns an `IDynamicTeventObservation`, which ends them:

[!code-csharp[](observing-tevents.cs#dynamic_observer)]

A dynamic observer gets the tevents of every unit of work that commits after `ObserveTevents` returns. So a view that creates
its observer first, and then reads the data that it shows, misses no change: the observer gets every change that the read
didn't see.

There are two ways to end a dynamic observer. Both drop the tevents that are queued for it:

- **`Dispose` doesn't wait** for a call that is already running. So a view that is disposed on its UI thread can't deadlock
  with an observer that waits for that thread. A stop of the engine or the endpoint, and
  [waiting for the observers](#waiting-for-the-observers), still wait for that call.
- **`EndAsync` waits,** without blocking a thread, until no call to the observer is running. Use it if the observer itself
  publishes tevents. A stop of the engine or the endpoint rejects all publishes, including those of observers, so await
  `EndAsync` before you begin the stop. The task completes on the thread that finishes the observer's last call, so a
  synchronous callback may block on it. If the observer itself calls `EndAsync`, it throws, because it would wait for itself.

[!code-csharp[](observing-tevents.cs#ending_a_dynamic_observer_that_publishes)]

## Waiting for the observers

A batch job or a tool may need all observers to finish before it reports, exports or backs up data:

[!code-csharp[](observing-tevents.cs#awaiting_the_observers)]

The call waits, without blocking a thread, until every tevent that has been committed so far has been observed by all its
observers. This includes tevents that the observers publish during the wait. Tevents that other code publishes during the
wait may or may not be included. So use it only where you control what else runs.

## Observers in an endpoint

An [endpoint](endpoints.md) declares composed observers by overriding `ObserveTevents`. They get both the tevents that are
committed in the endpoint itself and those that arrive from other endpoints. A tevent from another endpoint was committed by
its publisher, so it is queued for its observers when it arrives.

An endpoint subscribes to other endpoints' tevents when it starts. A dynamic observer in an endpoint can therefore observe
only types that the endpoint's declaration subscribed to for it, in its `Declare` override:

[!code-csharp[](endpoints.cs#subscribing_for_dynamic_observers)]

To observe exactly-once tevents from other endpoints, you need an exactly-once endpoint. It receives them exactly once,
through its inbox, as for any other subscription to them.
