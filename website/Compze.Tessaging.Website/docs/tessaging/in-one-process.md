# Tessaging in one process: the LocalTessagingEngine

Many applications need Tessaging only inside one process: one part of the application publishes tevents, and other parts
handle them, so that the parts don't depend on each other. For this, register the LocalTessagingEngine in the application's
container. You need no endpoint, no transport and no host. Everything except observers runs on the caller's thread.

## Composing the engine

One call registers the engine in a container, and declares all its handlers:

[!code-csharp[](in-one-process.cs#usings)]

[!code-csharp[](in-one-process.cs#composing_the_engine)]

- **One engine per container.** Registering a second one throws an exception.
- **The handlers are fixed when the container is built.** You can't register a handler later.
- **Handlers get their dependencies as parameters.** After the tevent, a handler can have up to 15 parameters, which are
  resolved from the unit of work that delivers the tevent. The unit of work itself, an `IUnitOfWorkResolver`, can be one of
  them. If a handler needs more dependencies, resolve them from it.
- **A handler can be synchronous, or return a `Task`.** [What publishing does](#what-publishing-does) describes which
  handlers each publish method runs.

The callback gets an `ILocalTessagingEngineBuilder`. The builder of an [endpoint](endpoints.md) implements the same
interface. So a method with a parameter of this type can declare an application's handlers both for a container without
endpoints and for an endpoint. The handlers need no change if you later divide the application into several endpoints:

[!code-csharp[](in-one-process.cs#declaring_in_a_method)]

To register the engine with these handlers, call `LocalTessagingEngine(AccountHandlers.Declare)`. In an endpoint, call the
method from the declaration's `Declare` override.

### When the container can't supply what a handler takes

A handler with a dependency that isn't registered would fail every time it runs. The engine therefore checks the
dependencies of every handler and observer, and doesn't run if one is missing. The error names each such handler, and the
dependency path to what is missing.

- **The check runs the first time that the engine is used,** not when the container is built. The first use is when
  anything in the container publishes a tevent, navigates, creates a dynamic observer or resolves the
  `ILocalTessagingEngine`. The check covers all handlers, whichever one that use concerns. An
  [endpoint](endpoints.md#what-handlers-depend-on) makes the same check when it is built.
- **To make the check at startup, resolve the `ILocalTessagingEngine` there.** An application needs it anyway, to stop the
  engine.
- **Some dependencies aren't checked,** such as those that a handler resolves itself. They are the same as
  [for an endpoint](endpoints.md#what-handlers-depend-on).
- **A test can turn the check off,** when it declares all handlers of an application to test a part of it. Call
  `AllowHandlersWithMissingDependencies()`, from Compze.Tessaging.Hosting.Testing, on the engine's builder.

## Publishing tevents

There are two interfaces for publishing tevents. Which one to use depends on whether the code runs in a *unit of work*. A
unit of work is a scope of the container combined with a `System.Transactions` transaction. The two begin and end together,
so all effects of the unit of work commit or roll back together.

**Outside a unit of work,** such as in an application's own classes, publish through `IIndependentTeventPublisher`. It is a
singleton, so a class can have it as a constructor dependency. Each publish runs in a new unit of work:

[!code-csharp[](in-one-process.cs#application_class)]

[!code-csharp[](in-one-process.cs#publishing_independently)]

It throws an exception if there is an ambient transaction, because the publish would join that transaction instead of being
independent.

**Inside a unit of work,** such as in a handler, publish through `IUnitOfWorkTeventPublisher`. A handler gets it as a
parameter. Code that creates a unit of work itself resolves it from the unit of work:

[!code-csharp[](in-one-process.cs#publishing_in_a_unit_of_work)]

It throws an exception if there is no ambient transaction.

Both interfaces can publish every kind of tevent, with `Publish` or `PublishAsync`. Publishing an `IExactlyOnceTevent`
writes to a database within the transaction. `Publish` does this synchronously, and `PublishAsync` asynchronously.

## What publishing does

In the publishing process, the handlers of a tevent *participate* in the publish:

- **They run before `Publish` returns,** on the publisher's thread, within the publisher's transaction.
- **They run in the order in which they were declared,** whichever types they subscribe to. So a handler can rely on what
  the handlers declared before it did.
- **If a handler throws, the publish fails.** The publisher gets the exception, and the unit of work rolls back, including
  the effects of the handlers that ran before.
- **A handler can publish tevents too,** through the `IUnitOfWorkTeventPublisher` that it has as a parameter. The handlers
  of those tevents participate in the same unit of work.
- **`Publish` runs only synchronous handlers.** If any of the handlers returns a `Task`, `Publish` throws an exception
  before any handler runs. The message says to call `PublishAsync`, or to make the handler synchronous. Waiting for a `Task`
  on the calling thread would require a free thread-pool thread, which a busy process may not have. `PublishAsync` runs both
  kinds of handlers.
- **A [taggregate](~/docs/concepts.md#taggregate) publishes its tevents with `Publish`,** so all handlers of its tevents in
  its own process must be synchronous. The compiler treats a lambda that only throws as one that returns a `Task`. Declare
  such a handler as a method instead.

So a handler is part of the publisher's change: the publisher and its handlers commit together, or not at all. If something
should happen only after the change has committed, and must never cause it to fail, use an [observer](observing-tevents.md)
instead.

## Stopping

Stop the engine before you dispose the container:

[!code-csharp[](in-one-process.cs#stopping_the_engine)]

- **What a stop does.** From the moment the stop begins, the engine rejects every unit of work that hasn't published through
  it before, and every tommand navigated to it. It waits, without blocking a thread, until the units of work that have
  published have committed or rolled back, and until the observers have observed every committed tevent.
- **A stop is final.** The engine can't be started again. Calling `StopAsync` again joins the same stop.
- **Timeout.** After 30 seconds, the stop is forced. If it still hasn't finished five seconds later, `StopAsync` throws a
  `TimeoutException` that names the observers that are still running. The stop continues, and `Stopped` reports the outcome
  when it ends. Cancelling the token passed to `StopAsync` forces the stop immediately. It doesn't cancel the stop.
- **Not in a unit of work that has published.** `StopAsync` throws immediately if you call it in a unit of work that has
  published through the engine, because the stop and the unit of work would wait for each other.
- **Observers that publish.** When the stop has begun, a publish from an observer is rejected, and the failure is reported.
  If a dynamic observer's publishes must complete, end the observer with `EndAsync` before the stop. See
  [dynamic observers](observing-tevents.md#dynamic-observers).
- **Disposal doesn't stop the engine.** If the container has created the engine, and you dispose the container before the
  stop has finished, the disposal throws `System.InvalidOperationException`, whether it is synchronous or asynchronous. The
  remaining observations are dropped, and the exception says how many. The container still disposes its other components.
- **In a generic host.** A host that got its container through `MicrosoftServiceProviderFactory` or
  `CompzeAutofacServiceProviderFactory` disposes the container when the host is disposed. Stop the engine in a hosted
  service of your own, whose `StopAsync` awaits `ILocalTessagingEngine.StopAsync`. The host stops its hosted services before
  it disposes the container.
- **Synchronous disposal.** After the engine has stopped, `Dispose` disposes the container's components on the calling
  thread. If a component requires asynchronous disposal, `Dispose` throws `System.InvalidOperationException` and disposes
  nothing. You can then still await `IAsyncDisposable.DisposeAsync`.
- **A fatal failure stops the engine.** If the engine itself fails and can't recover, such as when an observer's queue fails
  outside the call to the observer, the engine stops immediately. Publishing then throws an exception with the failure as its
  cause, and the `Stopped` task faults with the failure. The application decides what happens to the process.

## What a container without endpoints doesn't have

A tevent published in a container without an endpoint is delivered only to the handlers in that container. To send an
exactly-once tommand, you need an exactly-once [endpoint](endpoints.md), which registers `IUnitOfWorkTommandSender` and
`IIndependentTommandSender`. The engine doesn't register them.

The engine also executes strictly-local tueries and tommands, through `ILocalTypermediaNavigatorSession` and
`IIndependentLocalTypermediaNavigator`. See [Typermedia](~/docs/typermedia/introduction.md).
