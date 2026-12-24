---
name: an-approved-change-needs-no-separate-go-to-release
description: "Magnus 2026-12-24: once he has approved a change, release it without asking him again, a breaking one too"
metadata:
  type: feedback
---

Once Magnus has approved a change, I release it without asking him for a go to release it, also when it's breaking.

**Why:** on 2026-12-24 I asked whether I might release 0.118.0-alpha, whose public API he had approved, as soon as its trial in Cloyt had gone well.
He answered: "yes. once I have approved a change, you need no separate approval to release it. Just do it."

**How to apply:**
- His approval covers what he saw. If the change comes to differ from it in the public API, a protocol, a format or a guarantee, take that to him
  first.
- Everything else that a release needs stays: the review, CI, `C-Verify-ReleaseCommit`, a trial where I planned one, and word to the consumers' heads
  before a breaking one.
- Patch releases with bug fixes are mine by the role anyway.
