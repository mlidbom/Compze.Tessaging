# Offline ordering partitions

You can take an [ordering partition](ordering-partitions.md) offline. The endpoint then holds the partition's tessages, unhandled,
until the application brings it online again. Meanwhile, the endpoint handles the tessages of its other partitions. Use this when
the application knows that the tessages can't be handled for some time, and that retrying soon won't help. An example is messages
for a recipient who is away.

[!code-csharp[](offline-ordering-partitions.cs#taking_partitions_offline)]

- **`IOrderingPartitions`** has the methods `TakeOffline` and `BringOnline`. It is in the container of every endpoint that declares
  an ordering partitioner. Both methods take effect immediately, and repeating a call has no effect.
- **While a partition is offline,** the endpoint still receives and stores its tessages, and preserves their order. It doesn't try
  to handle them, so they get no failed handling attempts, and don't count toward the 20 tessages that the endpoint handles at the
  same time.
- **A handling attempt that is already running continues to its end.** If it fails, the tessage is held, before the others in the
  partition. A tessage that is waiting to be retried is held immediately.
- **When the partition is online again, its tessages are handled in their order,** after the tessages that the endpoint is about to
  handle at that time. So a tessage for which the partitioner returned `null`, and that arrived while the partition was offline, is
  handled before them.
- **The time offline doesn't count toward the endpoint's `RetryPolicy`,** which measures only the handling attempts and the waits
  between them.
- **At-least-once tommands in the partition are held too.** When the partition is online again, a tommand's next handling attempt
  still waits for the time that its registration's retry policy has set.

## What the application does

- **Store which partitions are offline.** Compze doesn't store this. When an endpoint's process starts, all partitions are online.
  So take the stored ones offline again in the endpoint's [`OnClaimed`](endpoints.md#one-process-at-a-time) work, which runs before
  the endpoint handles anything.
- **In a unit of work, call `IOrderingPartitions` after the commit,** with `OnCommittedSuccessfully`, as in the example.
- **Don't put a tessage that brings a partition online in that same partition.** It would never be handled.
- **Expect a handler to be running when its partition is taken offline.** It continues to its end.
