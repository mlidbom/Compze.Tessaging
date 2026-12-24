---
name: an-approved-change-needs-no-separate-approval-to-release
description: "Once Magnus has approved a change, release it without asking again (2026-12-24); what still needs a question first"
metadata:
  node_type: memory
  type: feedback
  originSessionId: 6007b39c-ecdf-477c-8bf1-410938aacc42
  modified: 2026-12-24T19:31:22.144Z
---

Once Magnus has approved a change, it needs no separate approval to be released. He wrote so to tessaging-head on 2026-12-24, when asked whether
0.118.0-alpha, a breaking release, could go out as soon as its trial in Cloyt had gone well: "yes. once I have approved a change, you need no separate
approval to release it. Just do it."

**Why:** he had approved the design and its public API already. Asking again at the release, and waiting for the answer, only leaves finished work lying on a
branch, where it looks forgotten: he had just asked why a topic said DONE while its branch wasn't merged.

**How to apply:**
- Release an approved change when it's ready, also a breaking one, without asking.
- It covers what he approved. A change to the public API, the network protocol, what is stored or a delivery guarantee that he hasn't approved
  still needs his approval first, also when it comes up during the work or a trial.
- Say in the topic when the release is out, rather than ask whether it may go out.
