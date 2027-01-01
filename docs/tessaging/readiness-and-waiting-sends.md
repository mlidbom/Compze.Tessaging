# Readiness and waiting sends

Endpoints discover each other after they have started, and an endpoint that restarts is unavailable for a moment. If you send a
tessage while its handler hasn't been discovered yet, or is restarting, the send doesn't fail immediately. What happens depends on the
kind of tessage:

- **A tevent** is held for the endpoints that will receive it. See [Delivery guarantees](delivery-guarantees.md).
- **An exactly-once tommand whose handler the endpoint knows** is stored in the outbox, bound to the handler's endpoint, and delivered
  when that endpoint is available. The send doesn't wait.
- **A tommand or tuery whose handler can't be reached** waits, and is sent as soon as the handler can be reached. This is a *waiting
  send*.

## Waiting sends

A send waits when no handler for its tessage can be reached:

- **A tuery or a typermedia tommand** waits when no connected endpoint handles it.
- **A tuery or tommand that is [addressed to an endpoint](~/docs/typermedia/endpoint-addressed-tessages.md)** waits when that endpoint
  isn't connected.
- **An exactly-once tommand** waits when it can't be bound to one endpoint. This is the case when no endpoint that handles it has been
  discovered, when several connected endpoints handle it, or when several known endpoints do and none of them is connected.

A send waits for at most the endpoint's *handler-availability timeout*. The default is 30 seconds, and the declaration can change it:

[!code-csharp[](readiness-and-waiting-sends.cs#declaring_timeout)]

This timeout uses the endpoint's registered `TimeProvider`, both for sends and for readiness. A test can advance that clock while a send
waits. The send always continues immediately when a handler becomes available, even if the clock doesn't advance.

A tuery or typermedia tommand is sent as soon as one endpoint that handles its type is connected. If several are, and it isn't addressed
to one of them, it waits until only one is. So you notice that several endpoints handle a type only when more than one of them is
connected.

The same applies to an exactly-once tommand. For example, when its handler moves to another endpoint, both endpoints may be connected for a
while. A send then waits until only one of them is, and the tommand is bound to that one. The tommands that were bound to one of them earlier
are still delivered to it, in order.

When the timeout expires, the send fails. See [When no handler comes in time](#when-no-handler-comes-in-time). A send that can never
succeed, such as of a type that isn't remotable, fails immediately.

**Calls from a [`TypermediaClient`](on-one-machine.md#calling-endpoints-from-a-process-that-hosts-none) wait in the same way,** also during
a restart. The client has its own handler-availability timeout, which is 30 seconds unless you call
`TypermediaClientBuilder.SetHandlerAvailabilityTimeout`. The time starts when the client has tried each address that its registry listed
when the client was built. So with `TimeSpan.Zero`, a call succeeds if the endpoint was available when the client was built, or has been
discovered since. Otherwise, it fails immediately.

## Calls during a restart

A tuery or typermedia tommand can also be sent just when the process of its endpoint ends, such as when a new version of the application
replaces it.

### When the endpoint stops normally

**An endpoint that stops normally loses no calls,** whenever they are sent:

- **A call that had arrived when the stop began** is executed, and gets its response. The only exception is a slow tuery when the endpoint
  hands over to a successor, which then [executes the tuery instead](#slow-tueries-in-a-handover).
- **Every later call** is rejected before it is executed. It then waits for the endpoint's next process, and is sent to that process when
  it is connected.

So a normal stop never causes a `TessageOutcomeUnknownException`, which means that a call may have been executed.

An endpoint stops normally when the application stops or disposes it, and when it hands over to its next process, unless the stop is
*forced*. A stop is forced when work, such as a handler, is still running after 30 seconds, when the token passed to `StopAsync` is
cancelled, and when the endpoint has a fatal failure. See [Endpoints](endpoints.md#the-lifecycle).

### Slow tueries in a handover

An endpoint *hands over* when it stops and a successor is expected. This is the case when the application calls
`IEndpoint.HandOverToSuccessorAsync`, and when another process has requested an endpoint that declares
[`EnableProcessHandover`](endpoints.md#handing-over-to-a-new-process).

So that a slow tuery doesn't delay the handover, the endpoint cancels the tueries from other endpoints and clients that are still running
one second after the stop began:

- **The handler's cancellation token is cancelled.** When the handler then throws an exception, whatever its type, the caller waits for the
  successor and sends the tuery to it. The successor executes the tuery from the start.
- **If the handler returns a result despite the cancellation,** the caller gets this result.
- **If the handler ignores its token,** the stop waits until the handler has finished, or until the stop is forced after 30 seconds. So for a
  fast handover, a tuery handler that can run for more than a second must
  [observe its token](~/docs/typermedia/navigating.md#deadline-and-cancellation).

Everything else finishes as when the endpoint stops without a successor: all tommands, the tueries that end within the second, and the
tueries that the endpoint sends to itself.

A tuery that the endpoint cancels can fail, although it would have got its result in a stop without a successor:

- **No successor comes in time.** The tuery fails when the caller's handler-availability timeout expires.
- **The call's deadline is too short** for the wait and for an execution from the start.
- **The calling endpoint is stopping too.** It doesn't wait for a successor, so the tuery fails immediately.
- **The stop waits for the tuery's caller.** For example, the endpoint executes a tommand whose handler calls another endpoint, and that
  endpoint sends a tuery back. The tuery then waits for the successor, and the successor for the end of the stop, which is forced after 30
  seconds.

If the tuery fails while it waits for the successor, it throws a `TessageNotExecutedException`, as described
[below](#when-no-handler-comes-in-time). You can safely repeat it, although its handler may have run in part, because the handler only reads.

### When the process crashes, the stop is forced or the connection is lost

What happens to a call then depends on whether it may have been executed:

- **If no process can be reached at the endpoint's address, the call wasn't executed.** This is the case, for example, in the first second
  after a crash. The call waits for the endpoint's next process, as after a normal stop. If the same process can be reached again after
  all, the call is sent to it again.
- **If the connection is lost after the call was sent, and before its result arrives, the call may have been executed.** What happens next
  depends on its kind:
  - **A tuery is sent once more,** because it only reads. If the endpoint's process is gone, the tuery waits for the next one. If no process
    comes in time, or if the connection is lost a second time, the call fails with a `TessageOutcomeUnknownException`. So the handler can run
    more than once for one call, and [must only read](~/docs/typermedia/navigating.md#what-a-navigation-guarantees).
  - **A typermedia tommand is never sent again.** It fails immediately with a `TessageOutcomeUnknownException`.

### How long a call waits

The handler-availability timeout limits the total time that a call waits, however many processes it is sent to. So a call to an endpoint
that has stopped permanently fails when the timeout expires, like a call to one that has been unavailable for longer. The call's own
deadline and its cancellation token can end the wait sooner.

## When no handler comes in time

If the timeout expires before a tuery or typermedia tommand could be sent, the type of the exception shows what the caller knows about the
handler:

| Exception | Meaning |
|---|---|
| `HandlerUnavailableException` | **The endpoint that handles the type is down.** The caller has discovered it earlier. It has since stopped, crashed or become unreachable, and no new process of it has started. The `InnerException` contains the failure, if there was one, such as an `EndpointStoppingBeforeExecutionException` or an `IOException`. |
| `NoHandlerForTypermediaTypeException` | **No endpoint that the caller has discovered handles the type.** Most likely, the endpoint isn't deployed, or doesn't announce itself in the registry that the caller uses. The handler can also be at a registered address that the caller couldn't connect to. `FailedConnections` lists these addresses, each with the exception that explains why. |
| `MultipleHandlersForTypermediaTypeException` | **Several connected endpoints handle the type,** and the call isn't addressed to one of them. |

All three derive from `TessageNotExecutedException`: the call wasn't executed, or it is a tuery that was
[cancelled in a handover](#slow-tueries-in-a-handover). In both cases, you can safely repeat it. A call that may have been
executed throws a `TessageOutcomeUnknownException` instead, as described [above](#calls-during-a-restart).

**To handle a server that is down, catch the first two.** A caller can't know what an endpoint handles if it has never discovered that
endpoint. So a `TypermediaClient` that was built while the server was down throws the second one:

[!code-csharp[](readiness-and-waiting-sends.cs#server_is_down)]

The send of an exactly-once tommand fails with a `NoHandlerForTessageTypeException` if no endpoint that handles its type has been discovered.
It also fails in these cases, with an exception whose message lists the endpoints:

- **Several connected endpoints handle the type.** Stop the one that should no longer handle it.
- **Several known endpoints handle the type, and none of them is connected.** Start the one that should handle it.

If exactly one endpoint that handles the type has been discovered, and it is down, the send doesn't fail, and the tommand waits in the outbox.

## Sending while the endpoint stops

This section describes what an endpoint that is stopping sends to others. For the calls that others send to it, see
[above](#when-the-endpoint-stops-normally).

When an endpoint stops, it first handles the tessages in its inbox, with [some exceptions](endpoints.md#stopping). From the moment when the
stop begins, no send waits for another endpoint to be discovered or connected, so that a waiting handler doesn't delay the stop. A handler
can still send a tommand to another endpoint:

- **If the endpoint knows an endpoint that handles the tommand,** the tommand is stored in the outbox when the handler's unit of work commits,
  as usual. It is delivered after the endpoint has started again, exactly once, and after everything that was sent to that endpoint before it.
  If several known endpoints handle it, it goes to the one that was connected when the endpoint stopped.
- **If the endpoint knows none,** the send throws a `NoHandlerForTessageTypeException` immediately, even if it was already waiting. If it
  knows several, and none of them is connected or more than one is, the send also fails immediately.

A failed send has the same consequences as while the endpoint runs. In a transactional handler, the handling attempt fails, and the
endpoint's retry policy decides what happens next. In a handler of a tevent that a nontransactional handler returned, the failure is fatal:
the endpoint stops, and runs the nontransactional handler again when it is started again.

Tuery handlers, tevent observers and other work outside transactions can also still send tueries and typermedia tommands to other endpoints
while the endpoint stops. The caller waits for the result, so these calls can't be stored for later:

- **If exactly one endpoint that handles the call is connected, or the call is addressed to a connected endpoint,** the call is executed, and
  the stop waits for it, within its 30 seconds. If the other endpoint is stopping too, or has stopped, the call fails immediately instead of
  waiting for that endpoint's next process, even if it was already waiting. A tuery whose connection is lost isn't sent again, and fails with
  a `TessageOutcomeUnknownException`.
- **Otherwise,** the call fails immediately, even if it was already waiting.

A call that fails immediately throws the same exception as [when its timeout expires](#when-no-handler-comes-in-time). After the stop has
ended, every such call throws an `InvalidOperationException`.

Disposing a `TypermediaClient` doesn't wait for its calls. A call that waits for an endpoint fails immediately in the same way. A call that an
endpoint is executing fails with a `TessageOutcomeUnknownException`.

So let an endpoint discover its peers before you stop it. This may not have happened yet when its start completes. To wait for it, await the
endpoint's readiness. An exactly-once endpoint stores which endpoints it has discovered, so it needs to discover each one only once. An
endpoint with an empty database, as in a test, knows none yet.

## Readiness

With waiting sends, the first callers after a start wait until the endpoints have discovered each other. To wait before the application
accepts any traffic instead, await the endpoint's readiness:

[!code-csharp[](readiness-and-waiting-sends.cs#awaiting_readiness)]

`AwaitReadinessAsync` completes when the endpoint can reach a handler for each of the types, that is, when a send of each type wouldn't have
to wait:

- **A type that the endpoint itself handles** is always ready.
- **An exactly-once or at-least-once tommand** is ready when exactly one endpoint that handles it is connected, or when none is and exactly one is
  known.
- **A tuery or typermedia tommand** is ready when exactly one endpoint that handles it is connected.
- **An [endpoint-addressed](~/docs/typermedia/endpoint-addressed-tessages.md) type,** which several endpoints can handle, is ready when at
  least one of them is connected.

`ReadinessTypes` collects the types by reflection, so types that you add later are included automatically:

- `ReadinessTypes.FromAssemblyContaining<T>()`: the types in the assembly of `T`.
- `ReadinessTypes.FromNamespaceOf<T>(ancestorLevels)`: the types in the namespace of `T`, or the given number of levels above it, and in all
  namespaces below that.
- `ReadinessTypes.From(...)`: the types that you pass.

They include only tueries, typermedia tommands, exactly-once tommands and at-least-once tommands, the kinds with exactly one handler. An empty
set, or a type of another kind passed to `From(...)`, throws an exception immediately.

`AwaitReadinessAsync` waits for the endpoint's handler-availability timeout, or for the `timeout` that you pass. If the timeout expires, it
throws an `EndpointNotReadyException` that names every type that can't be reached, and why. Its `cancellationToken` ends the wait sooner, such
as when an orchestrator's readiness probe times out. The endpoint continues to run, and you can await its readiness again.

Readiness doesn't show whether another endpoint can already deliver its tevents to this one. For that, register
`BestEffortSubscriptionNotifications.OnDeliveryStartedOrResumedFrom` in the subscriber. The first call confirms that the publisher has
registered the subscriber's subscriptions, and has started its best-effort delivery to it. A tuery in the other direction can succeed before
that. The same handler is called after a later gap. See
[Refreshing a subscriber after a gap](delivery-guarantees.md#refreshing-a-subscriber-after-a-gap).

Use readiness for an orchestrator's readiness probe, and to detect a wrong configuration once, at startup, instead of in every call that
times out. Waiting sends cover later restarts.
