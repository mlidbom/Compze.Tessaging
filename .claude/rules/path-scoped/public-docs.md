---
paths:
  - "website/**"
---

# Magnus's requirements for compze.net's pages

`website/Compze.Tessaging.Website` contains compze.net's pages on Tessaging and Typermedia. Each release
publishes them, from its commit, so update a page in the change that changes what it describes. `README.md`,
at the repository's root, says how to check them, and how to publish a correction between releases.

- **Describe Compze as it is now.** No warnings about limits that no longer exist, no outdated lists of what
  isn't there yet, and no notices that what a page documents is supported: "a big fat notice that what is
  documented on a page is actually supported... Is just plain strange." If what is true now is unclear, ask
  Magnus.
- **No design deliberation:** not how a design came about, nor why its alternatives were rejected. "Thinking
  out loud about our design choices and why we made them" belongs in `dev_docs/`, if anywhere.
- **Every term is defined before it's used, in an order a newcomer can follow.**
  [Concepts](https://compze.net/docs/concepts.html) defines Compze's vocabulary (tessage, tevent, taggregate,
  tomponent...) in the order the terms build on each other, and links to the page that explains each. Add a
  new term there too: `site/docs/concepts.md` in the repository mlidbom/Compze.Website.
- **One page per new concept:** "All in one page makes for one hell of a challenge to someone new to
  this."
