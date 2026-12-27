# Typermedia in one process

An API can be used inside one process. Strictly-local tueries and tommands are executed in the process that declares their handlers, starting
on the caller's thread. Nothing is serialized, and you need no endpoint. The LocalTessagingEngine from
[Tessaging in one process](~/docs/tessaging/in-one-process.md) executes them.

## Strictly-local tueries and tommands

This example has an application's account settings, as a resource with two forms:

[!code-csharp[](in-one-process.cs#strictly_local_tessages)]

A strictly-local tuery passes its own type as the first type argument of its base class. Strictly-local tueries and tommands never leave their
process, and the remotable navigator doesn't accept them. So they need no type ids, and their resources don't have to be serializable.

## Declaring the handlers

Declare the handlers where you register the engine, with `RegisterTypermediaHandlers`:

[!code-csharp[](in-one-process.cs#composing)]

A handler can be synchronous or asynchronous. After the tuery or tommand, it can have up to 15 dependencies as parameters, which are resolved
from the tuery's scope or the tommand's unit of work. One of them can be the scope itself, as an `IScopeResolver`, or the unit of work, as an
`IUnitOfWorkResolver`. If a handler needs more dependencies, resolve them from it. In an endpoint, declare the same handlers in the
`RegisterTueryHandlers` and `RegisterTypermediaTommandHandlers` overrides.

## Executing them

There are two navigators, just as there are two publishers for tevents. Which one to use depends on whether the code runs in a unit of work.

**Outside a unit of work,** such as in an application's own classes, use `IIndependentLocalTypermediaNavigator`. It is a singleton, so a class can
have it as a constructor dependency. It executes each tommand in a new unit of work, which has committed when the call returns. It executes each
tuery in a new scope, without a transaction:

[!code-csharp[](in-one-process.cs#executing_independently)]

It throws an exception if there is an ambient transaction, because the execution would join that transaction instead of being independent.

**Inside a unit of work,** such as in a handler, resolve `ILocalTypermediaNavigatorSession` from the unit of work. It executes a tommand within the
caller's transaction, so both commit or roll back together. Without a transaction, this throws an exception. It executes a tuery in the caller's
scope, so the tuery sees what the caller has written:

[!code-csharp[](in-one-process.cs#executing_in_a_unit_of_work)]

If a handler throws, the caller gets the original exception, and the handler isn't run again.

## Executing asynchronously

Each navigator has an `ExecuteAsync` for each `Execute`, with the same semantics, for asynchronous callers, such as an ASP.NET Core route or an
asynchronous handler. A tommand's unit of work has committed when the task completes. The caller's transaction flows across the handler's awaits:

[!code-csharp[](in-one-process.cs#executing_asynchronously)]

`Execute` runs the handler on the calling thread, and so can only run a synchronous handler. If the handler returns a `Task`, `Execute` throws an
exception before the handler runs. The message says to call `ExecuteAsync`, or to make the handler synchronous. Waiting for a `Task` on the calling
thread would require a free thread-pool thread, which a busy process may not have. `ExecuteAsync` runs both kinds of handlers.

## Cancelling

Each call passes its cancellation token to the handler. A handler with a `CancellationToken` parameter after the scope or the unit of work, such as
`async (tommand, unitOfWork, cancellationToken) => ...`, can stop its work when the caller cancels. If the token is already cancelled, the call
doesn't run the handler.

`IIndependentLocalTypermediaNavigator` commits a tommand's unit of work only if the token hasn't been cancelled when the handler returns. So a cancelled
call commits nothing, even if its handler ignored the token. With `ILocalTypermediaNavigatorSession`, what the handler did commits or rolls back with the
caller's unit of work. In both cases, a cancelled call throws an `OperationCanceledException`.

`ExecuteAsync` blocks no thread while a handler awaits. Synchronous code in a handler runs on the current thread. So does a tommand's commit, because
System.Transactions commits synchronously. A synchronous handler blocks its thread until it returns, with both `Execute` and `ExecuteAsync`.

## The type determines whether a call is local or remote

A tuery or tommand is either strictly local or remotable, and the compiler ensures that each navigator gets only its own kind. The difference is one of
consistency. A strictly-local tommand commits with its caller's transaction. A remotable tommand can't. It commits in its own unit of work or, if it is a
non-transactional tommand, runs outside any. See [Serving the API](declaring-an-api.md#serving-the-api).

The remotable navigator can also call its own endpoint's APIs. It executes the call there, without the transport, exactly as another endpoint would. So if
you may later move an API to another endpoint, declare it as remotable from the start. You can then move it without changing the code that navigates it,
including navigation specifications. If you move a strictly-local API out of its process, its types change, and the compiler shows you every call that
relied on joining its caller's transaction.
