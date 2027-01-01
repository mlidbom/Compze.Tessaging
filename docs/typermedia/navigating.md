# Navigating a typermedia API

Code navigates remotable typermedia APIs through `IRemotableTypermediaNavigator`, both those of other endpoints and those of its own
endpoint. The navigator gets the results of tueries, and posts tommands. It sends each one to the endpoint that serves its type, which it
finds through endpoint discovery. You configure no addresses and no routes. If several endpoints serve the same API, each tuery and tommand
contains the id of its endpoint, and the code that navigates the API stays the same. See
[An API that several endpoints serve](endpoint-addressed-tessages.md).

## The navigating endpoint

The navigator belongs to an endpoint or, in a process that hosts none, to a
[`TypermediaClient`](~/docs/tessaging/on-one-machine.md#calling-endpoints-from-a-process-that-hosts-none). The two behave in the same way,
except that a client serves no types itself. The endpoint in this example doesn't serve any either. It navigates the accounts API from
[Declaring a typermedia API](declaring-an-api.md), and requires the type mappings of its tueries and tommands:

[!code-csharp[](navigating.cs#navigating_endpoint)]

Here, one process hosts both endpoints, in the environment from the [Endpoints](~/docs/tessaging/endpoints.md#the-environment) page. The code
is the same if they are in separate processes. See [Processes on one machine](~/docs/tessaging/on-one-machine.md).

[!code-csharp[](navigating.cs#hosting)]

The navigator is a singleton, so your classes can have it as a constructor dependency.

## One step at a time

`GetAsync` gets the result of a tuery. `PostAsync` posts a tommand, and returns its result. `Get` and `Post` do the same synchronously:

[!code-csharp[](navigating.cs#one_step_at_a_time)]

Each step uses a tuery or tommand from the resource that the previous step returned. Getting the start resource requires no network call,
because the tuery creates its result itself.

`Get` and `Post` are synchronous throughout: they don't wait for an asynchronous method. They block only the calling thread, so they also work
when all of the process's thread-pool threads are busy.

If the navigating endpoint serves the tuery or tommand itself, `Get` and `Post` run the handler on the calling thread, and so can only run a
synchronous handler. If the handler returns a `Task`, they throw an exception before the handler runs. The message says to call `GetAsync` or
`PostAsync`, or to make the handler synchronous.

## Navigation specifications

A `NavigationSpecification` describes a navigation of several steps as one value. Nothing runs until you navigate it:

[!code-csharp[](navigating.cs#navigation_specification)]

- **Start with a tuery or a tommand:** `NavigationSpecification.Get(tuery)` or `NavigationSpecification.Post(tommand)`. `tuery.Get()` and
  `tommand.Post()` do the same.
- **`Get` follows a link, and `Post` submits a form.** Both are created from the result of the previous step.
- **`Select` returns a value from the result of the previous step,** without a network call:

[!code-csharp[](navigating.cs#get_and_select)]

You can navigate a specification with any remotable navigator, as often as you like, with `navigator.NavigateAsync(specification)`,
`navigator.Navigate(specification)` or `specification.NavigateOn(navigator)`. So an API can publish its common navigations as
specifications in its [tapi](~/docs/concepts.md#tapi), which needs only Compze.Tessaging.Abstractions for this. Clients can use them directly,
or add more steps.

## What a navigation guarantees

### Deadline and cancellation

- **One deadline limits the whole navigation.** Pass it after the cancellation token, for example
  `navigator.GetAsync(tuery, cancellationToken, RemoteCallDeadline.Seconds(30))`. It includes the wait for an endpoint, the wait for transport
  capacity, and the wait for the response. The time starts when you create the deadline. Without a deadline, the whole navigation has five
  minutes, including all steps of a specification.
- **Each side uses its own clock.** This is the `TimeProvider` that is registered in the container of the caller or the receiver, by default
  `TimeProvider.System`. A call contains the time that is left when it is sent, and the receiver counts from the arrival. So the two clocks can
  show different dates. The caller still enforces the original deadline. If a test registers a test clock for the caller, create the deadline
  with the same clock, such as `RemoteCallDeadline.Seconds(30, clock)`. Without a clock, the deadline uses system time.
- **A handler can respond to cancellation.** If a handler has a `CancellationToken` as a parameter, after its scope or unit of work, it gets the
  call's token. The token is cancelled when the caller gives up, when the deadline expires, and when a stop is forced. The token of a tuery that
  another endpoint or a client sent is also cancelled when the server
  [hands over to its successor](~/docs/tessaging/readiness-and-waiting-sends.md#slow-tueries-in-a-handover) and the handler is still running one
  second after the stop began. So the handler of a slow tuery must observe its token, or it delays the handover. A handler can also resolve
  `IRemoteTypermediaCall` from its scope or unit of work. This has the same token, and the call's `Deadline`, which the handler can pass
  unchanged to further calls, where remote navigation is permitted.
- **Cancellation by the caller follows .NET's conventions.** `RemoteCallCanceledException` derives from `OperationCanceledException`, and
  contains the original token. Its `MayHaveExecuted` indicates whether repeating a post could do the work twice. A handler can still finish
  after its caller has stopped waiting.
- **When the deadline expires,** the call fails with a `TessageNotExecutedException` or a `TessageOutcomeUnknownException`, depending on
  whether it may have been executed. The cause is a `TimeoutException`.

### Servers that aren't available

- **A navigation waits for a server.** If no connected endpoint serves the type, or if several do, the navigation waits until exactly one does,
  for at most the navigating endpoint's handler-availability timeout. An endpoint-addressed tuery or tommand waits for its own endpoint. See
  [Readiness and waiting sends](~/docs/tessaging/readiness-and-waiting-sends.md), which also describes
  [what to catch when no server comes in time](~/docs/tessaging/readiness-and-waiting-sends.md#when-no-handler-comes-in-time).
- **A call that wasn't executed is sent again.** This applies if the server rejects the call because it is stopping, or if the server's process
  can't be reached any more. The call waits for the server's next process in the same way.
- **A server that stops normally loses no calls,** such as when a new version of its process replaces it. It executes the calls that had arrived
  when its stop began, and sends their responses. Every later call waits for its next process. If the server hands over to its successor, a
  [slow tuery](~/docs/tessaging/readiness-and-waiting-sends.md#slow-tueries-in-a-handover) is cancelled, and sent to the successor. See
  [Calls during a restart](~/docs/tessaging/readiness-and-waiting-sends.md#calls-during-a-restart).
- **A [forced stop](~/docs/tessaging/readiness-and-waiting-sends.md#when-the-endpoint-stops-normally) can end a call while its handler is still
  running.** A stop is forced, for example, if a handler is still running after 30 seconds. The call of a tommand can then fail with a
  `TessageOutcomeUnknownException`, and a tuery can be sent again. The endpoint retains the handler's scope until the handler finishes.
- **A tuery is sent once more if its connection is lost.** This doesn't happen in a normal stop. It happens if the server's process crashes or is
  killed, if its stop is forced, or if the network fails, before the result has arrived. The tuery is sent to the same process if that still
  exists, and otherwise to the server's next process. In a navigation of several steps, only this tuery is repeated. If the connection is lost a
  second time, or if no next process comes in time, the call fails with a `TessageOutcomeUnknownException`.
- **So a tuery's handler can run more than once for one call, and must only read.** One run may still be in progress when the next begins. If a
  handler changes something, use a tommand.
- **Two Compze versions may be unable to communicate.** Processes that use different versions of the transport protocol don't connect to each
  other. A navigation that only such a receiver could serve waits for a server, and then fails with a `NoHandlerForTypermediaTypeException`. Its
  `FailedConnections` contains the receiver's address, with a `ProtocolVersionMismatchException` that names the version of each process. A process
  that starts the receiver itself can replace it with one that uses its own Compze packages, and repeat the call. If the receiver has replaced
  one that the caller had discovered, the call fails with another `TessageNotExecutedException`, whose message says which process to upgrade.

### Transactions and the endpoint's own API

- **Navigating within a transaction fails immediately,** because a remote tuery or tommand can't be part of the caller's transaction.
- **An endpoint can navigate its own API.** If the navigating endpoint serves the type itself, the call is executed there, immediately, even if
  another endpoint serves the type too, unless the call is addressed to that one. It is executed exactly as in another endpoint, but without the
  transport: it is serialized, runs in its own scope or unit of work, and has the same guarantees. The caller gets a copy of the handler's
  result. So you can move an API to another endpoint without changing the code that navigates it.

### Failures

- **You can safely repeat a call that fails with a `TessageNotExecutedException`.** The request was never sent, was rejected before it was
  executed, or is a tuery that was cancelled when the server handed over to its successor. For example, no server came in time, or the receiver
  can't resolve the type of the tessage or deserialize its body.
- **If a handler fails, the caller gets a `TessageHandlerFailedException`.** Its `Message` is a long text for diagnosis, with the address, the kind
  of call, and the handler's exception with its stack trace. To show or log parts of it, use `OriginalExceptionType`, the full .NET name of the
  exception's type, and `OriginalExceptionMessage`, the exception's message. If the handler's result can't be serialized, these describe the
  serialization's exception.
  - **Don't base decisions in code on the type.** The code would break when the exception is renamed.
  - **Return expected situations in the result of the tuery or tommand,** not in an exception's message. The caller can then recognize the situation
    and act on it. A message is only text, and looks the same as that of an unexpected error.
- **The effects of a failed tommand depend on its kind.** The unit of work of an at-most-once tommand rolls back if the handler throws, or if its
  result can't be serialized and encoded in UTF-8. If the handler of a non-transactional tommand throws, what it did before remains. If its result
  can't be serialized, the handler isn't run again.
- **A `TessageOutcomeUnknownException` means that the call may have taken effect.** Check the state of the application before you repeat such a
  post. A server that stops normally never causes this exception. It can have these causes:
  - **The connection is lost before a tommand's response arrives,** because the server's process crashes or is killed, its stop is forced, or the
    network fails.
  - **The caller stops waiting after the call has been sent,** because the deadline expires, or because the `TypermediaClient` is disposed.
  - **The connection between the server and its database is lost** before the database has confirmed the commit.

### How often a tommand is executed

- **The transactional effects of an at-most-once tommand commit at most once for each post.** If the handler throws, it isn't run again. There is
  one exception: if the domain database chose the handler's transaction as the victim of a deadlock, which the database's error code shows, the
  handler is run again immediately, in a new unit of work, up to five times in total. Its effects outside the transaction, such as an email, then
  happen again each time. After a failure during the commit, the handler isn't run again, and the caller can't determine whether the commit took
  effect.
- **The handler of a non-transactional tommand runs at most once for each post.** It isn't run again even after a deadlock, so its work outside the
  database happens at most once for each post. Only the call's deadline limits how long it can run. At the deadline, its token is cancelled, and the
  caller immediately gets a `TessageOutcomeUnknownException`, but the handler continues until it returns.
- **The handler of a tuery isn't run again if it throws.**
- **Posts aren't deduplicated.** If you post the same tommand twice, it is executed twice. The navigator itself never sends a tommand again if it may
  have been executed.
