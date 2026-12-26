# Which readers skip unknown members

An unknown member is a member in the JSON that the reader's version of the type doesn't have. An older reader can use
the members that it knows of a result or of a published tevent. But it can't safely execute only a part of a request, or
restore only a part of its own state. So the purpose of the read determines what happens to unknown members. This
applies to the whole value, including nested members.

| Reader | What it reads | Unknown members |
| --- | --- | --- |
| Typermedia client | The result of a tuery or tommand | Skip |
| Typermedia endpoint | A tuery or tommand | Reject before calling the handler |
| Subscribing endpoint | An exactly-once or best-effort tevent from another endpoint | Skip |
| Endpoint that handles a TessageBus tommand | The tommand, including a deferred one that it sent to itself | Reject |
| Publishing endpoint | A tevent that it scheduled, and the tessages that a nontransactional tommand handler returned, when their transaction is retried | Reject |
| Tevent store, taggregate snapshot store, DocumentDb | The values that the owner stored | Reject |

- **The object that is read doesn't contain a skipped member,** unless its type declares a `[JsonExtensionData]` member.
  That member receives the skipped values.
- **`[RemovedMembers]` on a type declares members to discard.** Every reader then discards them.
- **Everything else is checked in both cases:** the type map, required members and the format of known values.
- **A tevent of a type that the subscriber doesn't map stops the subscriber.** See [advertised types that an endpoint
  doesn't map](advertised-types-an-endpoint-does-not-map.md).

## Exactly once, in order

Skipping a member doesn't affect exactly-once, in-order delivery:

- **The sender always sends the same body to the same receivers.** The outbox stores the body together with its
  receivers, and numbers the committed rows for each pair of sender and receiver. After a crash, it sends the stored
  body again. If an acknowledgement is lost, or the sender fails to mark the tessage as received, the same inbox can
  receive the tessage again. In none of these cases is the tessage serialized or routed again. If another endpoint takes
  over the handler, the row isn't moved to that endpoint, whose inbox deduplicates independently.
- **The inbox stores the body as it arrived.** One transaction stores the body and advances the high-water mark for the
  sender. If a new tevent has observers, it is deserialized for them in the same transaction. If that fails, the
  transaction rolls back for the whole batch.
- **A redelivery can't overtake the original.** The inbox processes one batch at a time from each sender, and this
  includes both storing and queueing it. Only tessages that the inbox didn't already have are queued. After a crash, the
  receiver queues the unhandled rows before it accepts new tessages.
- **Every read of a tessage uses the same reader.** `TransportTessage.Incoming` determines the kind of the tessage from
  its mapped type id, both when it arrives and when it is read from the inbox again, after a restart or for a retry by
  an administrator. So observers and handlers get the same members, and the same check of the tessage's identity.
- **Nothing else changes:** not the inbox row, the order, the handling transaction or the retry policy.

Best-effort delivery uses the same reader, without an inbox.

When a TessageBus tommand is rejected, the receiver records a handling failure. A typermedia caller gets the rejection
in the response to its call.

## The publisher's copy

A publisher rejects unknown members when it reads its own tevents, because skipping them would lose data:

- **A scheduled tevent.** `Inbox.ScheduledTeventPublication` is an internal tommand in the publisher's own inbox, and
  contains the tevent. When it is due, the publisher deserializes the tevent and publishes it.
- **The result of a nontransactional tommand handler.** If the transaction that delivers the result is rolled back and
  retried, `AtLeastOnce.PendingTommandResult` deserializes the returned tessages from the JSON that it made of them.
- **A tevent store.** When a taggregate both stores and publishes a tevent, its tevent store rejects unknown members in
  what it reads. Only a subscriber that reads the published copy skips them.
