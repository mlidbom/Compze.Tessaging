---
name: handled-and-received-tessages-are-deleted-at-once
description: "Why the inbox deletes a handled tessage in its unit of work and the outbox deletes received ones in passes a second apart (Magnus 2026-12-20, \"for now\"), and what to know before changing it"
metadata:
  type: project
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

Since 0.83.0-alpha (2026-12-20) an exactly-once endpoint stores only what it must still handle or deliver. The inbox deletes a handled tessage's row
in the unit of work that handles it. `Outbox.Cleanup` deletes received tessages' rows in passes a second apart, except the one that the next delivery
may declare as its predecessor. A tevent without subscribers has no rows. The measurements of both ways are in
`dev_docs/measurements/deleting-handled-tessages-at-once-or-keeping-them.md`.

**Why:** Cloyt's domain database had 92,000 handled tessages that nothing read. Magnus instinctively preferred a careful cleanup job at low load. The
measurements showed that the inbox's delete costs nothing at peak load, while a job under load reduced throughput by 3 to 40%. He chose deleting at
once "for now", and said that the history for investigating problems "is not to be sneezed at".

**How to apply:**
- If storing a history is considered again, start from that document: a history needs its own index for the job's order, and the job must not run
  under load.
- Deleting in the acknowledgement's transaction, or once for each acknowledgement, cost MySQL and SQL Server up to 38% of their throughput.
  Delete outside the delivery stream, in batches.
- Two scenarios on MySQL are still up to a fifth slower: see the `performance:` comment at `Outbox.Cleanup`. Magnus, 2026-12-20: "Fine tuning
  performance on MySql can wait."
- What the outbox may delete is part of the guarantee: [[exactly-once-in-order-is-a-cornerstone]].
- How the engines' durable commits differ on this hardware, and why SQL Server retains plans compiled on empty tables, is in the shared memory of
  Compze.DbPool, `C:/Dev/Compze.DbPool/.aigents/memory`. Read it before drawing conclusions from a measurement.
