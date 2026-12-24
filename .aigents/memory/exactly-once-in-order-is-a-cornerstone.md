---
name: exactly-once-in-order-is-a-cornerstone
description: "Magnus's bar for every change to delivery: exactly once and in order for each pair of endpoints, by construction. Walk a design through the guarantee before implementing it, and put the analysis in the report"
metadata:
  type: feedback
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

Magnus, 2026-07-16, taking back a design he had approved (choosing a tommand's receiver at delivery): "One of the fundamental differences with
Compze is that we put reliability, predictability, and maintainability FIRST... we guarantee not just exactly once, but, on a peer<>peer basis,
exactly once IN-ORDER. As long as a message does not permanently fail handling in the receiving endpoint, order is guaranteed with the default
settings."

**Why:** the guarantee rests on the structure: everything between a sender and a receiver goes through that pair's single ordered delivery stream,
and the receiving endpoint discards duplicates. The rejected design looked elegant and passed my analysis of the order, but broke exactly-once
when another endpoint took over a handler: the receiver's check for duplicates is per endpoint, so a tommand delivered and not yet marked as
received could be handled again by the successor. Its order held only because two operations happened to share a lock.

**How to apply:**
- Before implementing any change to outbox, inbox, delivery streams, routing or fan-out, walk the guarantee through the new design, with every
  window in which a process can crash or a mark can fail, and with the replacement of a handler's endpoint. Put the analysis in the report.
- "Holds by construction" is the bar. "Holds because these two operations happen to share a lock" is a defect, even when true. Where a guarantee
  rests on such a thing anyway, say so in a comment there.
- Flexibility, such as a successor that takes over by itself, never outranks the guarantee. It becomes an explicit administrative act.

The retraction is recorded in `src/Compze.Tessaging/dev_docs/DONE/durable-peer-topology.md`. How the numbering keeps the guarantee today, walked
through: `src/Compze.Tessaging/dev_docs/how-the-outbox-numbers-each-pairs-tessages.md`.
