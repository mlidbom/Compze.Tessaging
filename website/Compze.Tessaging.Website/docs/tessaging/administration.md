# Administering endpoints

When the handling of a tessage fails, an exactly-once endpoint retries it for as long as its `RetryPolicy` allows. It then marks the
tessage failed, and continues with the tessages after it. A tessage that the endpoint can't deserialize is marked failed at its first
handling attempt. Through an endpoint's administration, you can list the failed tessages, retry them when you have fixed the cause, and
observe failures when they occur.

Every endpoint serves its own administration API. Currently, you can access it only in the endpoint's own process, through the `Navigator`
of the `ITessagingAdministration` in the endpoint's container.

## Listing and retrying failed tessages

The administration API is a typermedia API. `EndpointAdministration` contains its entry points. Each resource contains the tueries and
tommands that you can continue with, such as the next page and the retry:

[!code-csharp[](administration.cs#retrying_failed_tessages)]

### Finding failed tessages

- **A page contains at most 100 failed tessages, with the oldest mark first.** Tessages that were marked at the same time are in the order
  in which the inbox received them. Follow each page's `Next` tuery until it is null. A retried tessage that fails again gets a new mark
  time, so it can appear twice while you read the pages. A best-effort endpoint has no inbox, and returns an empty page.
- **To start at a specific mark time,** use `EndpointAdministration.FailedTessagesMarkedSince(time)`. The time is inclusive. Don't poll from
  the last mark time that you have seen. The inbox sets a mark's time before the transaction commits, so a mark with an earlier time can
  commit later, and you would miss it. Instead, observe `ITessageMarkedFailed`, and recover from
  `IAdministrationTeventsDropped.EarliestDroppedAt`.
- **To get the tessages themselves,** use `EndpointAdministration.FailedTessagesOf<TTessage>(markedSince)`. The time is optional. The
  pages contain only tessages of the type, including derived types. The endpoint deserializes each entry's `Tessage`. For a tevent, this is
  the tevent without its [publisher wrapper](tessage-types.md#tevents-of-several-publishers). If a matching tessage can't be deserialized,
  the typed read fails, but an untyped read still
  returns its stored body and retry tommand. If another process runs the endpoint, a typed read first refreshes the endpoint's type
  catalog, to include types that the running process has marked.
- **To find a tessage by its id,** use `EndpointAdministration.FailedTessageWithId(id)` or `FailedTessageWithId<TTessage>(id)`. They return
  `Option.None` if the inbox has no failed tessage with that id. The typed method also does so if the type doesn't match.
- **A failed tessage shows what failed and how:** its sender, the name of its type, its body as the endpoint's serializer wrote it, the number
  of failed handling attempts, how long it had been failing, when it was marked failed, and the failure of the last attempt.

### Retrying

- **A retried tessage is handled out of order.** It lost its place in its sender's order when it was marked failed, and a retry can't restore
  it. The inbox handles it like a tessage that has just arrived, and its retry policy starts again.
- **You can safely repeat a retry.** Posting a retry for a tessage that is no longer marked failed, such as one that has already been retried,
  has no effect.
- **A failed nontransactional at-least-once tommand can't be retried.** Its `Retry` is null, because its failure result has already committed.
  To resume the operation, send a new tommand with a new id.
- **Retry while the endpoint runs.** A retry is rejected if the endpoint hasn't started yet, or if its stop has ended.
- **Not within a transaction.** Navigating within a transaction fails, as with every navigator of remote APIs.
- **A cancellation token,** passed to `GetAsync` or `PostAsync`, ends the wait. If you cancel a retry before the endpoint has recorded it, the
  tessage is still marked failed, and you can retry it again. A retry that the endpoint has recorded completes.

### Failed tessages whose type no longer exists

A failed tessage is still listed if its type has since been removed from the endpoint's code: deleted, or without its
[type id](~/docs/type-ids.md). The same applies to a tevent if the type of its publisher wrapper has been removed.

- It is listed with the last name that its type had. `ITessageMarkedFailed` reports it with that name after each start of the endpoint,
  without the tessage itself.
- Its `Retry` is null, because nothing could handle it. If you post a retry that you got while the type still existed, this throws an
  `InvalidOperationException`, and the tessage is still marked failed.
- Typed reads, such as `EndpointAdministration.FailedTessagesOf<TTessage>`, don't return it.
- When the endpoint has the type again, the tessage is read, reported and retried like any other.

A tessage that hasn't been handled or sent yet is different: the endpoint doesn't start without its type. See
[Deleting a tessage type](#deleting-a-tessage-type).

### Separate navigators

Only an `IAdministrationNavigator` accepts the tueries and tommands of the administration API, and it accepts no others. The compiler checks
this.

## Deleting a tessage type

An endpoint doesn't start if it still has work to do for a tessage whose type has been removed from its code: deleted, or without its
[type id](~/docs/type-ids.md). These tessages prevent the start:

- **a tevent or a tommand that it hasn't sent yet,** to any endpoint, even one that is down or will never return
- **a tessage that it has received and hasn't handled yet**
- **a [scheduled tevent](scheduled-tevents.md)** that it hasn't published yet

The endpoint has guaranteed to deliver or handle each of them, and can't do this without the type. The start fails before the endpoint sends or
handles anything, so the previous version can continue. If the endpoint [hands over between processes](endpoints.md#the-lifecycle), the previous
version has already stopped, and you must start it again. The error names each type, the number of tessages, and the endpoints that they are for,
and says what you can do. For a tevent scheduled with Compze 0.104.0-alpha or earlier, it can contain the type's id instead of its name.

To delete a type without this error:

1. **Release a version that has the type, but no longer publishes, sends or schedules it.** The endpoints that receive it still handle it.
2. **Wait until no tessages of the type are left.** The following SQL lists them, for an endpoint named `Orders`, in its domain database. In
   PostgreSQL, use `false` instead of the zeros after `IsReceived` and `IsStranded`:

   ```sql
   -- To send: by type and receiving endpoint. A tevent's type is listed inside that of its wrapper, such as PublisherTevent`1[[Sales.OrderPlaced, Sales]].
   -- Held: how many of them are held for an endpoint that Orders requires and hasn't discovered since it started.
   SELECT n.CurrentName, d.EndpointId, COUNT(*) AS Tessages, COUNT(h.TessageId) AS Held
   FROM Orders_OutboxTessages t
   INNER JOIN Orders_OutboxTessageDispatching d ON d.TessageId = t.TessageId
   INNER JOIN TypeIds n ON n.Id = t.TypeId
   LEFT JOIN Orders_OutboxHeldTevents h ON h.EndpointId = d.EndpointId AND h.TessageId = d.TessageId
   WHERE d.IsReceived = 0 AND d.IsStranded = 0
   GROUP BY n.CurrentName, d.EndpointId;

   -- To handle: by type. Scheduled tevents are listed as ScheduledTeventPublication, and have their type's id in their Body.
   SELECT n.CurrentName, COUNT(*) AS Tessages
   FROM Orders_InboxTessages t
   INNER JOIN TypeIds n ON n.Id = t.TypeId
   WHERE t.Status = 0
   GROUP BY n.CurrentName;
   ```

3. **Release a version without the type.**

If tessages are left that nobody needs, such as tevents for an endpoint that will never return, delete them with the SQL in the error. First stop
every process that runs the endpoint, whatever its version, because a running process has the tessages in memory, and may still send or handle
them. Tessages that the endpoint sends later still arrive once and in order.

These tessages don't prevent the start:

- **A tessage that is marked failed.** It is listed without its type, as described [above](#failed-tessages-whose-type-no-longer-exists).
- **A tessage that the endpoint has given up sending.** This happens if the receiving endpoint returned while this endpoint was running, and no
  longer handled the tessage's type.
- **A tevent whose own type has been removed, but whose wrapper type still exists,** such as a wrapper of an interface that the tevent implements.
  It is sent like any other. If it has been received, it is marked failed, like a tessage that the endpoint can't deserialize.

## Tevents held for a required endpoint

An endpoint stores the tevents that it publishes for each [endpoint that it requires](delivery-guarantees.md#required-endpoints) until it discovers
that endpoint. If the required endpoint will never start, release a version that no longer requires it. Then stop every process that runs the
endpoint, whatever its version, and delete the tevents that are held. For an endpoint named `Orders`, in its domain database:

```sql
-- What is held, and for which endpoints.
SELECT EndpointId, COUNT(*) AS Tevents FROM Orders_OutboxHeldTevents GROUP BY EndpointId;

-- Deletes what is held for one of them, and leaves what is held for the others.
DELETE FROM Orders_OutboxTessageDispatching
WHERE EXISTS (SELECT 1 FROM Orders_OutboxHeldTevents h
              WHERE h.EndpointId = '6d1e4c8a-93b7-4f25-a0c8-7e5b2d9f3a16'
                AND h.EndpointId = Orders_OutboxTessageDispatching.EndpointId
                AND h.TessageId = Orders_OutboxTessageDispatching.TessageId);
DELETE FROM Orders_OutboxHeldTevents WHERE EndpointId = '6d1e4c8a-93b7-4f25-a0c8-7e5b2d9f3a16';
DELETE FROM Orders_OutboxTessages
WHERE NOT EXISTS (SELECT 1 FROM Orders_OutboxTessageDispatching d WHERE d.TessageId = Orders_OutboxTessages.TessageId);
```

## Observing failures: administration tevents

An endpoint publishes *administration tevents* about itself, for those who administer it. Only Compze publishes them. To observe them, override
`ObserveAdministrationTevents` in the endpoint's declaration:

[!code-csharp[](administration.cs#observing_administration_tevents)]

- **`ITessageHandlingAttemptFailed`:** an attempt to handle a tessage failed, and the inbox has recorded this. The tessage is then retried or marked
  failed. This tevent is published once, and not again after a restart.
- **`ITessageMarkedFailed`:** the inbox marked a tessage failed. The tevent is published after the mark has committed and the inbox has released the
  tessage, so an observer can retry it immediately. It is published again after each start of the endpoint, for each tessage that is still marked
  failed, in case the process ended before the first publish. So an observer must be able to handle the same mark more than once.
- **Typed tevents:** `ITessageHandlingAttemptFailed<TTessage>` and `ITessageMarkedFailed<TTessage>` also contain the tessage. Use them to observe only
  one type of tessage, such as one kind of tommand. For a tevent, the tessage is the tevent without its wrapper. If the tessage can't be
  deserialized, or if its type no longer exists, only the untyped tevent is published.
- **`IAdministrationTeventsDropped`:** some administration tevents were dropped before they reached their observers. An observer that builds state
  from them should then read the failed tessages again, by passing `EarliestDroppedAt` to `FailedTessagesMarkedSince` or
  `FailedTessagesOf<TTessage>`. For a mark that was published again after a restart, `EarliestDroppedAt` uses the original mark time.

Administration tevents differ from application tevents, and `ObserveTevents` doesn't observe them:

- **They can report something that rolled back.** `ITessageHandlingAttemptFailed` reports a handling attempt whose unit of work rolled back.
  Observers of application tevents get only committed tevents.
- **They never slow down the handling that they report.** Publishing one adds it to a bounded queue in memory, in constant time. Each observer has its
  own bounded queue, and gets its tevents one at a time, in order, on another thread than the handling's. Tevents that don't fit in a full queue are
  dropped, and the observers of `IAdministrationTeventsDropped` are notified.
- **No transaction.** Each call runs in a new scope of the container, without a transaction.
- **Failures are reported, not retried.** If an observer throws, the exception is reported as a background exception of the endpoint, and the observer
  continues with its next tevent.
- **They have no handlers.** They are never handled in a transaction or through the inbox. So a failing observer can't block the endpoint that it
  administers.
