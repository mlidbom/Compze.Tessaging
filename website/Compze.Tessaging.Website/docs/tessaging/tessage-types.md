# Tessage types: the type is the contract

Every tessage is an instance of a .NET type. The interfaces that the type implements determine its kind, which handlers
receive it, whether it can leave its process, and what its delivery guarantees. The interfaces are in the
`Compze.Tessaging.TessageTypes` namespace.

## Tevents: interfaces in a hierarchy

A tevent says that something happened. Declare tevents as interfaces that inherit from each other. Each one adds what
distinguishes it from the interface it inherits:

[!code-csharp[](tessage-types.cs#tevent_hierarchy)]

Classes implement the interfaces. Only the code that publishes a tevent uses its class:

[!code-csharp[](tessage-types.cs#tevent_classes)]

### Routing by type

A tevent is delivered to every handler whose subscribed type is compatible with the tevent's type, by .NET's own rules of
type compatibility. Given these subscriptions:

[!code-csharp[](tessage-types.cs#routing_by_type)]

| Published | `IAccountTevent` handler | `IAccountRegistered` handler | `IAccountImported` handler |
|---|---|---|---|
| `AccountRegistered` | ✔ | ✔ | |
| `AccountImported` | ✔ | ✔ | ✔ |
| `AccountEmailChanged` | ✔ | | |

A subscriber subscribes to exactly the tevents it needs, and also receives matching types that are added later. If you add
`IAccountRegisteredBySupport : IAccountRegistered`, the subscribers to `IAccountRegistered` receive it without any change.
You need no routing configuration, and no type checks in handlers.

> [!TIP]
> Subscribe to interfaces, never to tevent classes. A subscriber to a class misses the tevents of classes that are added
> later. The classes are also an implementation detail of the publisher, which may refactor them.

[Teventive](~/Compze/Teventive/Taggregates/_docs/definition.md) explains how to design a hierarchy of tevents for an entity
that publishes them.

### Tevents nest only in tevents

Declare each tevent interface nested in the tevent interface that it is a kind of, as
[tevent naming](~/Compze/Teventive/Taggregates/_docs/tevent-naming.md) shows. The full name of a tevent then describes it,
from the root of the hierarchy down. A subscriber to a tevent interface receives every tevent nested in it.

The package Compze.Tessaging.Abstractions contains analyzers that warn about code that breaks this rule. They run in every
project that references the package, directly or through another package. To turn one off, add a line to the `[*.cs]`
section of your `.editorconfig`, such as `dotnet_diagnostic.CompzeTeventive0013.severity = none`.

<a id="CompzeTeventive0013"></a>

#### CompzeTeventive0013: A tevent interface is nested in a type that is not a tevent interface

[!code-csharp[](tevent-nesting.cs#CompzeTeventive0013)]

Nobody can subscribe to the class that contains the tevent, and the name of the class reads as part of the tevent's name.
If the tevent is a kind of another tevent, nest it in that tevent's interface, and inherit from that interface. If the
tevent is the root of a hierarchy, declare it directly in a namespace.

<a id="CompzeTeventive0014"></a>

#### CompzeTeventive0014: An interface that is not a tevent interface is nested in a tevent interface

[!code-csharp[](tevent-nesting.cs#CompzeTeventive0014)]

`IAccountTevent.INamed` reads as a kind of account tevent, but isn't one. If the interface describes what several tevents
have in common, make it a tevent interface that inherits from the one it is nested in. Then nest those tevents in it, so
that a subscriber to it receives them all:

[!code-csharp[](tevent-nesting.cs#CompzeTeventive0014-fixed)]

Declare an interface that isn't a tevent outside the hierarchy.

### Tevents of several publishers

Several publishers can publish the same type of tevent, such as when taggregates inherit from or contain each other. The type of
the tevent alone then doesn't tell a subscriber which of them published it.

So every tevent is published in a *wrapper*, an `IPublisherTevent<TTevent>`, whose own type identifies the publisher. Declare a
wrapper interface for each publisher, with a covariant (`out`) type parameter:

[!code-csharp[](tessage-types.cs#publisher_wrappers)]

- A subscriber to `IBorn` receives every birth, whoever published it.
- A subscriber to `IMammalTevent<IBorn>` receives the births of zebras and tigers, but not of other animals. Its handler gets
  the wrapper, whose `Tevent` property is the tevent.

Compze.Teventive's base classes wrap the tevents of taggregates automatically. If the publisher doesn't wrap a tevent, Compze
wraps it in a `PublisherTevent<TTevent>`, which doesn't identify the publisher.

### What a tevent's type promises about its delivery

Three interfaces declare where a tevent is delivered, and with which guarantees. Neither the publisher nor the subscribers
configure this:

[!code-csharp[](tessage-types.cs#delivery_contracts)]

| The tevent implements | It is delivered | Guarantee |
|---|---|---|
| `ITevent` | Only in the container that publishes it. | Its handlers there run within the publisher's transaction. |
| `IRemotableTevent` | Also to the endpoints that subscribe to it. | Best-effort: not stored, deduplicated or retried. |
| `IExactlyOnceTevent` | Also to the endpoints that subscribe to it. | Exactly once: stored in the publisher's transaction, deduplicated by its `Id`, and retried when its handling fails. |

[Delivery guarantees](delivery-guarantees.md) describes each guarantee in full.

## Tommands: exactly one handler

A tommand tells its one handler to do something. The transactional effects of an exactly-once tommand commit once.
The base class `Remotable.ExactlyOnce.Tommand` supplies the id that is used for deduplication.

[!code-csharp[](tessage-types.cs#tommand)]

Send it through `IUnitOfWorkTommandSender` or `IIndependentTommandSender`, which exactly-once endpoints provide. See
[Endpoints](endpoints.md).

For work outside the database, declare an `IAtLeastOnceTommand` with a stable `TessageId`. The same senders send it, and the
receiving endpoint stores it durably. The work can run more than once, but its result commits once. See
[Nontransactional tommand handlers](nontransactional-tommand-handlers.md).

Typermedia has its own tommands. Their callers wait until they are handled, and may get a result. There are three kinds:

- **Strictly-local tommands** are executed in the caller's process.
- **At-most-once typermedia tommands** are executed by the endpoint that serves them, in a unit of work.
- **Non-transactional typermedia tommands** are executed by the endpoint that serves them, outside any unit of work.

See [Typermedia](~/docs/typermedia/introduction.md).

## Tueries: a question with one answer

A tuery asks its one handler for a result, and changes nothing. Its type declares the type of the result:

[!code-csharp[](tessage-types.cs#tuery)]

Tueries are part of [Typermedia](~/docs/typermedia/introduction.md).

## One handler, and design rules for types

Each tommand type and each tuery type has exactly one handler. Registering a second one throws an exception at the
registration. A tevent type can have any number of handlers.

Compze also rejects a type that contradicts itself, such as one that is both a tommand and a tevent, or both remotable and
strictly local. It checks a type the first time that a tessage of the type is published or sent, or that a handler is
registered for it. To check all your types at once in a test, pass the assemblies that declare them to
`TessageTypeDesignRules`:

[!code-csharp[](tessage-types.cs#checking_the_vocabulary)]

It reports all types that break a rule in one failure.
