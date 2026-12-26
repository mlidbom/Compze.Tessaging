# Ordering partitions

By default, an exactly-once endpoint handles its tessages one at a time, in the order they arrived. Often only some
tessages need this order. For example, an endpoint that maintains a read model of orders must handle the tevents of each order
in sequence, but can handle the tevents of different orders concurrently. An *ordering partition* is a set of tessages that the
endpoint handles one at a time, in the order they arrived, concurrently with other partitions.

To use partitions, declare an *ordering partitioner* on the endpoint's builder. This is a function that returns the partition of
a tessage, or `null`. The endpoint calls it for each tessage whose handlers are ordered. Here, all tevents about an order are in
that order's partition:

[!code-csharp[](ordering-partitions.cs#declaring_an_ordering_partitioner)]

- **The tessages of a partition are handled one at a time, in the order they arrived,** whether another endpoint or the
  endpoint itself sent them.
- **Different partitions are handled concurrently,** up to 20 tessages at the same time. Use locks for state in memory that
  their handlers share. In the database, they can wait for each other's locks.
- **A tessage that keeps failing blocks only its own partition,** until the endpoint's `RetryPolicy` gives up and the tessage is
  marked failed. The partition then continues with the next tessage.
- **A tessage for which the partitioner returns `null` is ordered relative to all other ordered tessages.** It is handled alone:
  after every ordered tessage that arrived before it, and before every one that arrived after it. So a partitioner removes only
  the order between tessages of different partitions.
- **A tessage with only unordered handlers,** declared with `HandlingOrder.Unordered`, isn't in any partition. The partitioner
  isn't called for it.

## At-least-once tommands

The partitioner is also called for the at-least-once tommands of
[nontransactional handlers](nontransactional-tommand-handlers.md):

- **If it returns a partition, the tommand is ordered in that partition** until it is handled or marked failed. The later
  tessages in the partition wait for it, including those with transactional handlers. While the tommand waits for its next
  handling attempt, it retains its place in the order, and the tommands after it aren't started.
- **Its handling attempts count toward the `MaximumConcurrentHandlingAttempts` of its registration,** not toward the 20. The time
  between attempts counts toward neither.
- **If it returns `null`, the tommand is unordered,** as in an endpoint without a partitioner. It runs without waiting for the
  tessages that arrived before it.

So the tommands for one object, such as those that deliver messages to one agent, can run one at a time, in the order in which
they arrived. No transaction stays open while they run.

## Taking a partition offline

If the application knows that the tessages of a partition can't be handled for some time, it can take the partition offline. The
endpoint then holds the tessages, unhandled, until the partition is online again. See
[Offline ordering partitions](offline-ordering-partitions.md).

## The partition's id

The partitioner returns an `OrderingPartitionId`. Create it from what the tessage is about:

- **A `Guid`,** such as the id of an order, is converted implicitly.
- **`OrderingPartitionId.FromEntityId(id)`** creates it from an `EntityId`, such as that of a taggregate.
- **`OrderingPartitionId.FromName(name)`** creates it from a string, if there is no `Guid`, or if the partition isn't about one
  specific thing.

## What the partitioner must be

- **Deterministic.** It must return the same result for the same tessage as long as the process runs. It must use only the
  tessage, and do no input or output. The endpoint calls it once for each tessage, when the tessage enters the handling order, and
  again after a restart. Partitions aren't stored, so a new deployment of the endpoint can partition differently.
- **It gets a tommand, or a tevent** without its [publisher wrapper](tessage-types.md#tevents-of-several-publishers).
- **It must not throw.** The endpoint can't determine the order of its tessages without it. So if it throws, the endpoint stops
  with a fatal failure, which `IEndpoint.Stopped` reports. Fix the partitioner, and start the endpoint again.

The endpoint doesn't call the partitioner for a tessage whose body it can't read, such as after a deployment that changed its
class. The tessage is ordered as if the partitioner had returned `null`, and is marked failed at its first handling attempt.

## Choosing the partition

Partition by the largest unit whose tessages any handler in the endpoint needs in order. If one handler needs all tevents of a
customer in order, and another only those of an order, partition by customer. A partitioner affects all handlers of the tessages
that it assigns to partitions, including existing ones.
