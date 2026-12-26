# Advertised types an endpoint doesn't map

An endpoint's advertisement (`EndpointInformation.HandledTessageTypes`) lists every type it handles, its subscriptions to
other endpoints' tevents included, as type ids. Until 2026-12-01 every endpoint, and every pure client, resolved every
type id of every peer's advertisement, so each had to map every type of every endpoint it conversed with, even types it
never sends or publishes. Since the fatal path (`FatalFailures`), failing to was fatal. Magnus
(2026-11-24) wants no design that lets routing go wrong, or tevents go undelivered, without an exception.

## The design

- **What isn't mapped gets no route.** `ResolvedAdvertisement` is the one place an advertisement is resolved, for
  `KnownPeer` and `TypermediaRouter`, the router of an endpoint and of a `TypermediaClient`. A type id the local `ITypeMap` can't resolve
  (`ITypeMap.TryGetId(string)`) is left out.
- **That's safe for the single-handler kinds by construction.** Exactly-once tommands, typermedia tommands and tueries
  match only their own type. Whatever an endpoint sends, it maps, as it needs the type's id to serialize it, and a mapping
  is one-to-one, so a type id it can't resolve names nothing it sends.
- **For tevents, publishing asserts it.** A subscription matches every published wrapper assignable to it.
  `TeventTypeClosures` asserts, once per wrapper type, that the publisher maps the tevent's **type-closure**: every type
  a subscription matching the tevent can be built from. Then every subscription that matches the tevent resolves at the
  publisher, so one it can't resolve matches nothing it publishes. The assertion runs before participation, for both
  remote legs, and again on an outbox row before deciding the peer no longer accepts it (`Outbox.PeerLifecycleObserver`), since
  the row may come from an earlier run of the endpoint that mapped more.
- **The type-closure:** a subscription is a type assignable to `IPublisherTevent<IRemotableTevent>` that the published
  wrapper is assignable to: one of its supertypes, or one with type arguments changed through variance. A covariant
  argument may become any of its supertypes that still makes the type around it a subscription, so the walk follows
  those. Invariant parameters and value-type arguments leave the argument as it is. A contravariant parameter lets the
  argument become any type derived from it, in any assembly, so publishing a tevent whose type-closure has one throws.
  - **When in doubt, a type is included.** The endpoint must then map a type that perhaps no subscription can contain,
    which fails loudly. Leaving out one that a subscription can contain would lose the tevent silently.
  - `CovariantPosition` leaves out a supertype of an argument only when no valid type can have that supertype there,
    nor any type that variance makes of it, whatever the other arguments become. These violated constraints show it:
    - One that refers to no type parameter, such as `new()` or an interface.
    - One whose generic type the supertype doesn't implement, such as `where T : IEntity<T>` for `object`.
    - `where T : IComparable<T>`, if the supertype isn't convertible to what it is comparable to.
    - Any constraint, if variance can't change the supertype, and no constraint relates the type parameter to another one
      whose argument can be replaced.
  - Two cases where a violated constraint doesn't show it:
    - `IPair<out T, out U> where U : T`: `IPair<Derived, IOther>` is invalid if `Derived` doesn't implement `IOther`, but
      `IPair<object, IOther>` can be a valid subscription.
    - `ITevent<out T> where T : IConvertibleTo<T>`, with `IBox<out T> : IConvertibleTo<IBox<Base>>`: `ITevent<IBox<Derived>>`
      is invalid, but `ITevent<IBox<Base>>` is valid.
  - An array is walked like a type with a covariant argument, its element type: `Derived[]` converts to `Base[]`. It also
    converts to `IList<Base>`, although `IList<T>` is invariant, but `Base[]` is then possible too, so `Base` is found.
  - The walk visits a type once for each position where it can be, as the constraints there decide what its own
    arguments can become. It checks them against the constraints on the type around them and on the one around that, but
    no further out, so that the check depends on nothing but what identifies the visit. So it also includes what only a
    constraint further out makes impossible, as with `where T : IHolder<IHolder<Derived>>`.
  - .NET's own types are always mapped, so whether the walk finds those makes no difference to publishing. But they must be
    in the closure stored with a held tevent, or the tevent is deleted instead of stranded.
  - **Not covered:** the runtime converts an array of integers or enums to an array of any enum with the same underlying
    type, such as `int[]` to `DayOfWeek[]`, although C# doesn't. That enum can be in any assembly, so nothing can list the
    possible ones, and throwing would forbid even `byte[]` as an argument. So a publisher that doesn't map such an enum misses
    a subscription to a tevent with an array of it, without an exception.
- **A tevent of a type the receiver doesn't map is fatal at the receiver** (`ReceivedTessageTypes`). A tessage arrives
  only where the receiver's advertisement routes it, which lists only types it maps, so such a tevent is one whose type
  is new in a newer version of its contract assembly than the receiver runs, matching a subscription through a
  supertype. The receiver can't handle it and must not skip it. Its failure names the type, and the name and version of
  each assembly the type's parts are declared in, as the sender has them: every transport request carries them
  (`TransportRequest.PayloadTypeName`), since the receiver can't know a type it doesn't map.

## The contract rules (Magnus, 2026-11-28 and 2026-12-01)

- Peers can't be required to run the same version of a contract assembly. Only the endpoint that owns a contract
  assembly may run a newer version than the endpoints it converses with: "Consumer/subscriber endpoints do not go around
  changing the owner endpoint's types."
- A newer version only adds: it never removes a type or a supertype.
- When the owner, ahead, publishes a tevent type an older subscriber lacks, the subscriber stops until it is upgraded
  (option 1 on topic 1, "Definitely this"). So the subscribers are upgraded before the owner publishes a new subtype of
  what they subscribe to.

## Exactly-once in-order

- **Skipping:** routing decides which peers get a receiver row at publish, and which connection a tommand binds to at
  send. By the argument above, no subscription or handler that matches is skipped, so the rows are the same as if every
  type id resolved. Nothing in the delivery streams changes.
- **The receiver's fatal failure:** the receiver throws before its inbox admits the tevent, so nothing is recorded. Its
  publisher gets a failure, which it retries as churn, preserving the tevent's position in the pair's stream, with every
  later tessage of the pair behind it. The receiver stops; the publisher's retries then fail with `PeerUnreachableException`
  until the receiver runs again. Upgraded, it admits the tevent in order, and the stream goes on. Not upgraded, it stops
  again on the same tevent. A best-effort tevent may be lost, as best-effort delivery allows.

## Open: case 1 of topic 1, on hold (Magnus, 2026-12-01)

- **The case:** a subscriber that owns an interface the publisher's tevent implements, such as Audit's
  `IAuditedTevent`, may run a newer version of it that gives the interface a new supertype, and subscribe through that.
  The publisher can't know of it, and silently misses the subscription.
- **Proposed, not built (increment 3):** the advertisement carries the version of every contract assembly the endpoint
  maps, and publishing throws when a subscriber has a newer version of an assembly in the tevent's type-closure. It
  needs the versions persisted wherever advertisements are.
- **Rejected:** a contract rule that a newer version never changes an existing type's supertypes. Magnus: "Absolutely
  unfeasible. Modifying the interface inheritance hierarchy is pretty much the central method of refactoring a teventive
  system".
- **On hold:** Cloyt was unblocked by the design above, so Magnus takes time to consider carefully what is possible.
