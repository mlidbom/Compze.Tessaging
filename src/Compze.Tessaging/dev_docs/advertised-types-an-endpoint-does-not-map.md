# Advertised types an endpoint doesn't map

An endpoint's advertisement lists the type ids of all types that it handles, including its subscriptions to other
endpoints' tevents (`EndpointInformation.HandledTessageTypes`). An endpoint doesn't need to map all types that its peers
advertise. It ignores those that it doesn't map. This document explains why no tessage can then miss a receiver without
an exception, which Magnus requires (2026-11-24): no design may allow wrong routing, or tevents that aren't delivered,
without an exception.

## The design

- **A type that isn't mapped gets no route.** `Advertisement.ResolvedAdvertisement` resolves every advertisement, for
  `Peers.KnownPeer` and for `Routing.TypermediaRouter`, the router of both an endpoint and a `Client.TypermediaClient`.
  It leaves out a type id that the local `ITypeMap` can't resolve (`ITypeMap.TryGetId(string)`).
- **For tommands and tueries, this can't lose a receiver.** Exactly-once tommands, typermedia tommands and tueries match
  only their own type. An endpoint maps every type that it sends, because it needs the type's id to serialize the
  tessage. The mapping is one-to-one. So a type id that the endpoint can't resolve isn't the id of anything that it
  sends.
- **For tevents, an assertion at the publish ensures it.** A subscription matches every published wrapper type that is
  assignable to it. `Routing.TeventTypeClosures` asserts, once for each wrapper type, that the publisher maps the
  tevent's *type closure*: every type that a subscription matching the tevent can be built from. So the publisher can
  resolve every subscription that matches the tevent, and a subscription that it can't resolve matches nothing that it
  publishes.
  - The assertion runs before the participating handlers, for both exactly-once and best-effort delivery.
  - It runs again on an outbox row, before `Outbox.PeerLifecycleObserver` decides that the peer no longer accepts the
    tevent. The row may come from an earlier process of the endpoint, which mapped more types.
- **What the type closure contains.** A subscription is a type that is assignable to
  `TessageTypes.IPublisherTevent<IRemotableTevent>`, and that the published wrapper type is assignable to. So it is
  either a supertype of the wrapper type, or such a supertype with other type arguments, which variance allows:
  - *A covariant type argument* can be replaced by any of its supertypes with which the surrounding type is still a
    subscription. The type closure includes these.
  - *The argument of an invariant type parameter, or an argument that is a value type,* can't be replaced.
  - *A contravariant type argument* can be replaced by any type derived from it, in any assembly. So publishing a tevent
    whose type closure contains a contravariant type parameter throws an exception.
- **How the type closure is computed.** Each type is visited once, at the first position in which it can be a part of a
  subscription. If it can also occur in another position, its type arguments can be replaced by the same types there,
  unless the constraints on the surrounding type parameters differ. We know of no such case. A constraint that refers to
  another type parameter isn't checked before the type is constructed, so in such a case `MakeGenericType` throws an
  exception, and the problem isn't silent.
- **A tevent of a type that the receiver doesn't map is a fatal failure of the receiver**
  (`Transport.ReceivedTessageTypes`). A tessage arrives only if the receiver's advertisement matches it, and the
  advertisement lists only types that the receiver maps. So the type of such a tevent is new in a newer version of its
  tapi assembly than the receiver runs, and it matches a subscription through a supertype. The receiver can't handle the
  tevent, and must not skip it. The exception names the type, and the name and version of each assembly that declares a
  part of it, as the sender has them. The sender includes this in every request (`TransportRequest.PayloadTypeName` and
  `TransportRequest.ExactlyOnceTessage.TypeName`), because the receiver has no information about a type that it doesn't
  map.

## Rules for the versions of a tapi (Magnus, 2026-11-28 and 2026-12-01)

- **Peers don't have to run the same version of a tapi assembly.** But only the endpoint that owns the assembly may run
  a newer version than the endpoints that it communicates with: "Consumer/subscriber endpoints do not go around changing
  the owner endpoint's types."
- **A newer version only adds.** It never removes a type or a supertype.
- **A subscriber that lacks a published tevent type stops until it is upgraded.** This happens when the owner runs a
  newer version, and publishes a tevent type that an older subscriber doesn't have. Magnus chose this among several
  options: "Definitely this". So upgrade the subscribers before the owner publishes a new subtype of a tevent that they
  subscribe to.

## Exactly-once in-order

- **Ignoring a type id doesn't change the delivery streams.** Routing decides at the publish which peers get a receiver
  row, and at the send which receiver a tommand is bound to. As explained above, no subscription or handler that matches
  is ignored. So the rows are the same as if every type id could be resolved.
- **The receiver's fatal failure loses no exactly-once tevent.**
  - The receiver throws before its inbox admits the tevent, so nothing is recorded. The publisher gets a failure, and
    retries the delivery as after any other failure. The tevent keeps its position in the delivery stream to this
    receiver, and every later tessage in the stream waits behind it.
  - The receiver stops. The publisher's retries then fail because the receiver can't be reached
    (`PeerExchangeFailedException.IsPeerUnreachable`), until the receiver runs again.
  - If the receiver has been upgraded, it admits the tevent in order, and the delivery continues. If not, it stops again
    on the same tevent.
- **A best-effort tevent can be lost,** as best-effort delivery allows.

## Open: a newer version of an interface that the publisher's tevent implements

This case isn't handled. Magnus put it on hold on 2026-12-01.

- **The case:** a subscriber owns an interface that the publisher's tevent implements, such as an audit endpoint that
  owns `IAuditedTevent`. The subscriber may run a newer version of the interface that has a new supertype, and subscribe
  through that supertype. The publisher can't know this supertype. It ignores the subscription, and nothing reports it.
- **A proposal, not built:** the advertisement contains the version of every tapi assembly that the endpoint maps.
  Publishing throws an exception if a subscriber has a newer version of an assembly in the tevent's type closure. The
  versions must then be stored wherever advertisements are stored.
- **Rejected:** a rule that a newer version never changes the supertypes of an existing type. Magnus: "Absolutely
  unfeasible. Modifying the interface inheritance hierarchy is pretty much the central method of refactoring a teventive
  system".
- **Why it is on hold:** Cloyt can work with the design above, so Magnus takes the time to consider what is possible.
