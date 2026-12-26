# An API that several endpoints serve

A [tuery](~/docs/concepts.md#tuery) or [tommand](~/docs/concepts.md#tommand) normally goes to the only endpoint that handles its type.
But several endpoints can serve the same API. For example, an editor runs once for each open project. Every running editor can open a
document, and a caller wants a specific editor to do it. The type alone doesn't identify the editor.

An *endpoint-addressed* tuery or tommand does. It contains the `EndpointId` of the only endpoint that can execute it, as a URL contains its
host. The navigator sends it to that endpoint.

## Declaring the tueries and tommands

Inherit from the endpoint-addressed base class of the kind that you need, and pass it the id of the endpoint:

[!code-csharp[](endpoint-addressed-tessages.cs#tessages)]

| Kind | Base class |
|---|---|
| Remotable tuery | `Remotable.NonTransactional.Tueries.EndpointAddressedTuery<TResult>` |
| At-most-once typermedia tommand | `Remotable.AtMostOnce.EndpointAddressedTypermediaTommand`, or `...EndpointAddressedTypermediaTommand<TResult>` |
| Non-transactional typermedia tommand | `Remotable.NonTransactional.Tommands.EndpointAddressedTypermediaTommand`, or `...EndpointAddressedTypermediaTommand<TResult>` |

Each one implements `IEndpointAddressedTypermediaTessage`. Its `Endpoint` is set when the tessage is created, and never changes. If a class
can't inherit from the base class, implement `IEndpointAddressedTuery<TResult>`, `IEndpointAddressedTypermediaTommand` or
`IEndpointAddressedTypermediaTommand<TResult>` in it.

In all other respects, these are the kinds from [Declaring a typermedia API](declaring-an-api.md#the-kinds-of-typermedia-tessage), and are
handled in the same way.

## The resources fill in the endpoint

A resource knows which endpoint it belongs to, just as an account resource knows its account's id. It uses this to create its links and
forms:

[!code-csharp[](endpoint-addressed-tessages.cs#resources)]

A handler gets the id of its own endpoint as a dependency, and passes it to the resources that it returns:

[!code-csharp[](endpoint-addressed-tessages.cs#editor_endpoint)]

Each instance needs its own `EndpointId`. This editor's id is only valid for as long as its process runs. Store the id, and use it again
after a restart, in these cases:

- **Others must be able to reach the instance after it restarts.**
- **Exactly-once endpoints discover the instance.** They store every endpoint that they discover as a
  [known peer](~/docs/tessaging/delivery-guarantees.md), so a new id at each start would add another one each time.

## Navigating it

The code that navigates the API never specifies an endpoint. Here, the first two steps go to the directory of running editors, and the last
two go to the editor that has the project open:

[!code-csharp[](endpoint-addressed-tessages.cs#navigating)]

## Where the first link comes from

One endpoint, which every caller can reach by type, knows the others, and returns resources that lead to them. Here, it is a directory of the
running editors:

[!code-csharp[](endpoint-addressed-tessages.cs#directory_api)]

[!code-csharp[](endpoint-addressed-tessages.cs#directory_endpoint)]

Each editor adds itself after it has started:

[!code-csharp[](endpoint-addressed-tessages.cs#adding_editor)]

## What to expect

- **Only the endpoint that it is addressed to executes it,** even if the navigating endpoint handles the type itself. An endpoint that receives
  a tuery or tommand that is addressed to another endpoint rejects it before any handler runs, and the caller gets a
  `TessageNotExecutedException`.
- **It waits for its endpoint.** If the endpoint isn't connected, the navigation waits for it, for at most the navigating endpoint's
  handler-availability timeout. Then the call throws a `HandlerUnavailableException`, or a `NoHandlerForTypermediaTypeException` if that endpoint
  has never been discovered or doesn't handle the type. See
  [When no handler comes in time](~/docs/tessaging/readiness-and-waiting-sends.md#when-no-handler-comes-in-time).
- **It is still valid after a restart.** An endpoint that restarts with the same id gets a new network address. A tuery or tommand that was
  created before the restart is sent to the new address.
