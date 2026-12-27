---
name: exactly-once-in-order-is-a-cornerstone
description: "Magnus's requirement for every change to delivery: exactly once and in order for each pair of endpoints, by construction. Check a design against the guarantee before implementing it, and put the analysis in the report"
metadata:
  type: feedback
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

Magnus, 2026-07-16, retracting a design he had approved (choosing a tommand's receiver at delivery): "One of the fundamental differences with Compze
is that we put reliability, predictability, and maintainability FIRST... we guarantee not just exactly once, but, on a peer<>peer basis, exactly once
IN-ORDER. As long as a message does not permanently fail handling in the receiving endpoint, order is guaranteed with the default settings."

**Why:** the guarantee depends on the structure: everything between a sender and a receiver goes through that pair's single ordered delivery stream,
and the receiving endpoint discards duplicates. The rejected design looked elegant and passed my analysis of the order, but broke exactly-once when
another endpoint took over a handler: the receiver's check for duplicates is per endpoint, so a tommand delivered but not yet marked as received could
be handled again by the successor. The design preserved the order only because two operations happened to share a lock.

**How to apply:**
- Before implementing any change to outbox, inbox, delivery streams, routing or fan-out, check the new design against the guarantee, including every
  window in which a process can crash or marking a tessage can fail, and the replacement of a handler's endpoint. Put the analysis in the report.
- "Holds by construction" is the requirement. "Holds because these two operations happen to share a lock" is a defect, even when true. Where a
  guarantee depends on such a thing anyway, say so in a comment there.
- Flexibility, such as a successor that takes over automatically, never overrides the guarantee. It becomes an explicit administrative action.

`src/Compze.Tessaging/dev_docs/peers.md` describes the retraction too, under "Tommand receiver binding". For how the numbering preserves the guarantee today, see
`src/Compze.Tessaging/dev_docs/how-the-outbox-numbers-each-pairs-tessages.md`.
