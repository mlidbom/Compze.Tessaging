# Shared tomponents in Compze.Teventive: what is left

**This concerns code in [Compze's repository](https://github.com/mlidbom/Compze), not in this one.** The document came here in
December 2026, as a part of the plan for routing tevents by the type of their wrapper. That plan is built: see [the tevent
delivery model](../tevent-delivery-model.md#the-publisher-identifying-wrapper-carries-identity-nothing-else). The items below are
what was left of it, and were still open in Compze's code on 2026-12-26.

A **shared tomponent** is written once, and used by many classes of taggregates. Its owner publishes each of its tevents in an
**adopting wrapper tevent**, which is a tevent of the owner, and identifies the slot that the shared tomponent is in. The
published page [Shared
tomponents](https://github.com/mlidbom/Compze/blob/main/src/Compze.Teventive/Taggregates/_docs/shared-tomponents.md) describes it.

## Still open

- **No specification stores a tevent of a shared tomponent in the tevent store and reads it again.** It should work without
  changes to the store, because the store identifies a tevent by the type id of its complete wrapper type.
- **A shared tomponent can't be in a slot of another shared tomponent.** The owner of a `SharedTomponentSlot` must implement
  `ITeventiveInternals<TOwnerTevent, TOwnerTeventImplementation>`, which only taggregates and their own components do. The design
  allows it. A slot only needs a second way to publish through its owner.
- **A shared tentity can't be removed.** There is no counterpart of `TeventiveRemovableEntity`.
- **`TeventiveComponent` should eventually become `Tomponent`,** and the other `Teventive…` types and files should follow, as
  `Tentity` already has.

## Decided on 2026-07-12

- **The tevents of a taggregate's own components and entities get no wrapper of their own.** Their type belongs to one
  taggregate's tevent hierarchy, so it already identifies the publisher.
- **A shared tomponent's tevent has no `TessageId`, taggregate id, version or time.** The adopting wrapper tevent supplies them.
- **A subscription to the tevent type of a shared tomponent doesn't match when an owner publishes the tevent.** Compze translates
  only one level, that of the publisher's wrapper. To match at any depth, it would have to examine the levels of each wrapper at
  run time, which was rejected. So subscribe to a type that contains the adopting wrapper, such as
  `IPublisherTevent<IShippingAddressTevent<IPostalAddressChanged>>`.
