# Declaring a typermedia API

A typermedia API consists of *resources*: the .NET types that its tueries and tommands return. A resource contains its data, and
also what a caller can do next. Its *links* are tueries that get related resources. Its *forms* are tommands that act on it. A
caller never builds a request from an id and a URL template. It uses a link or a form of a resource that it already has, and the
compiler checks that the link or form exists.

## Links and forms

This example has an account resource, the link that gets it, and the tommands that act on accounts:

[!code-csharp[](declaring-an-api.cs#resource)]

[!code-csharp[](declaring-an-api.cs#tommands)]

`AccountResource.ChangeEmail` returns a form that already contains what the resource knows, the account's id. The caller supplies
only the new email. A tommand that declares a result, such as `OpenAccountTommand` and `ChangeEmailTommand`, returns it to its
caller. A tommand that declares none, such as `SendPasswordResetEmailTommand`, returns nothing. `SendPasswordResetEmailTommand` is a
non-transactional tommand, because a transaction can't roll back the email that its handler sends. The handler runs outside any
transaction: see [Serving the API](#serving-the-api).

The name of each type shows what it is:

- **A tuery or tommand** begins with a verb, and ends in `Tuery` or `Tommand`. `GetAccountTuery` returns one thing, a `List…Tuery`
  returns several, and `OpenAccountTommand` performs an action.
- **What they return** ends in `Resource`, or in `Page`.
- **The members that create them** are named for what they lead to or do: `AccountsStartResource.Account` and
  `AccountsStartResource.OpenAccount`.

Resources are serialized when they are sent between endpoints. So store their state in properties that the serializer can set, as in
the example. Links and forms can be methods that create them from that state.

You can add a member to a result, such as a display name to `AccountResource`. A client with an older version of the resource can still
read the account's id and email. If you add an option to `ChangeEmailTommand` or `GetAccountTuery`, upgrade the serving endpoint before
callers send it. An endpoint that doesn't know the option rejects the call before the handler runs. See
[Evolving a tapi](~/docs/tessaging/endpoints.md#evolving-a-tapi).

## The kinds of typermedia tessage

The caller of a typermedia tessage waits for the handler to run, and gets its result. You declare each kind by inheriting from a base
class in `Compze.Tessaging.TessageTypes`:

| Kind | Base class | Where and how it is executed |
|---|---|---|
| Remotable tuery | `Remotable.NonTransactional.Tueries.Tuery<TResult>` | By the endpoint that serves it, for callers in any endpoint. |
| At-most-once typermedia tommand | `Remotable.AtMostOnce.AtMostOnceTypermediaTommand`, or `...AtMostOnceTypermediaTommand<TResult>` | By the endpoint that serves it, for callers in any endpoint, in a unit of work. |
| Non-transactional typermedia tommand | `Remotable.NonTransactional.Tommands.TypermediaTommand`, or `...TypermediaTommand<TResult>` | By the endpoint that serves it, for callers in any endpoint, outside any transaction. |
| Strictly-local tuery | `StrictlyLocal.Tueries.StrictlyLocalTuery<TTuery, TResult>` | In the caller's process: see [Typermedia in one process](in-one-process.md). |
| Strictly-local tommand | `StrictlyLocal.Tommands.StrictlyLocalTommand`, or `...StrictlyLocalTommand<TResult>` | In the caller's process. |

The TessageBus's exactly-once tommand isn't a typermedia tessage: its sender doesn't wait until it is handled. See
[Tessage types](~/docs/tessaging/tessage-types.md).

## The start resource

Every API has a start resource, from which callers begin. `NewableResultLink<TResult>` is a tuery that creates its result itself, with
the result type's parameterless constructor. So getting the start resource requires no network call:

[!code-csharp[](declaring-an-api.cs#start)]

The links and forms of the start resource lead to everything else in the API. So a caller only needs to know `AccountsApi.Start`.

## Serving the API

An endpoint serves an API by registering handlers for its tueries and tommands. The endpoint's declaration has an override for each kind:

[!code-csharp[](declaring-an-api.cs#serving_endpoint)]

- **A tuery's handler runs in a scope, without a transaction,** because a tuery changes nothing. The handler can run more than once for one call.
  See [What a navigation guarantees](navigating.md#what-a-navigation-guarantees).
- **An at-most-once tommand's handler runs in a new unit of work.** Its transactional effects commit when it returns, and roll back if it
  throws.
- **A non-transactional tommand's handler runs in a scope, without a transaction.** Use it for work outside the database, such as sending an
  email, starting a process or running Git. In a unit of work, such work would hold a transaction open, which rolls back after 45 seconds.
  - Register the handler in `RegisterNonTransactionalTypermediaTommandHandlers`.
  - The handler runs at most once for each post. If it fails, what it did before the failure remains.
  - The call's deadline is its only time limit. See [What a navigation guarantees](navigating.md#what-a-navigation-guarantees).
  - To record something before it acts, the handler can execute a strictly-local tommand through `IIndependentLocalTypermediaNavigator`,
    which commits in its own unit of work. See [Typermedia in one process](in-one-process.md).
- **Dependencies are parameters.** A handler can have up to 15, which are resolved from its scope. One of them can be the scope itself, as an
  `IScopeResolver`, or the unit of work, as an `IUnitOfWorkResolver`, if the handler runs in one. If a handler needs more dependencies, resolve
  them from it. A non-transactional tommand's handler can also have the call's `CancellationToken` as its last parameter. The endpoint checks all
  dependencies when it is built. See [What handlers depend on](~/docs/tessaging/endpoints.md#what-handlers-depend-on).
- **Each type has exactly one handler.** Registering a second one in the same endpoint throws an exception. If two connected endpoints serve the
  same type, a navigation to it waits until only one does. If this takes longer than the navigating endpoint's handler-availability timeout, the
  navigation fails, and the exception names both endpoints. If several endpoints are meant to serve the same API, address each tuery and tommand
  to one of them. See [An API that several endpoints serve](endpoint-addressed-tessages.md).

Both best-effort and exactly-once endpoints can serve typermedia. Tueries and tommands are sent between endpoints like any other tessage. So map
their types to type ids, and require these mappings both in the serving endpoint and in the endpoints that navigate the API. See
[Type identities](~/docs/tessaging/endpoints.md#type-identities). The resources need no mapping.

Declare the resources, tueries and tommands in the [tapi](~/docs/concepts.md#tapi) of the subsystem that serves them. This is an assembly that
depends only on Compze.Tessaging.Abstractions. Both the serving endpoint and the code that navigates the API reference it.

[Navigating a typermedia API](navigating.md) shows how to use the API.
