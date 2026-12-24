---
name: what-the-2026-restructurings-decided-and-left-open
description: "Decisions of Magnus's behind the shape of Tessaging's namespaces, registrars and endpoint declarations, and what he left open, such as the contradiction in the transaction markers. Read before restructuring or renaming anything there"
metadata:
  type: project
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

From the restructurings of July 2026, taken over from Compze on 2026-12-24 and compared with the code then. The code policies in
`test/Compze.Tessaging.Tests.CodePolicies` enforce most of the first part.

**Decided:**
- **A namespace with `_internal` in it holds what another of our libraries uses, one with `_private` what none does.** All other namespaces hold public
  types alone. Both come below the concept they belong to.
- **Fine-grained namespaces stay.** Magnus undid a sweep that moved the tessage types into the root namespace: "do NOT remove fine grained namespaces
  with well defined purposes and plop everything into the root namespace."
- **A test project without Internals in its name gets no `InternalsVisibleTo`.** White-box specifications go to Compze.Tessaging.InternalSpecifications.
- **An exception type is public only when a consumer can catch it and recover.**
- **Handlers are registered by how the tessage is sent,** on the bus or by a typermedia navigator, not by whether it has a result.
- **TessageBus and Typermedia don't depend on each other,** and hosting knows nothing of either.
- **An endpoint declaration says what the endpoint is, the environment how it is deployed.** The reading order is
  `src/Compze.Hosting/dev_docs/hosting.md`, then `src/Compze.Tessaging/dev_docs/endpoint-declarations.md`.
- **An unqueued peer misses what is published until the publisher can deliver to it,** also when it is discovered and not connected yet. In July 2026 it was
  open whether the publisher should wait for the connection instead. The design that Magnus gave his go on 2026-12-04 covers it another way:
  `OnDeliveryStartedOrResumedFrom` tells the subscriber when delivery starts, and it then reads the publisher's state again. See
  [Compze tells a subscriber when delivery from a publisher starts or resumes](cloyt:topic?id=58d89563372f43d78778da4e6f35c529).

**Left open. All of it is public API, so Magnus's:**
- **The transaction markers contradict each other.** A strictly local tommand both must be sent within a transaction and can't be sent remotely from
  one, and `TessageTypeInspector` exempts it. Magnus: "papering over a design contradiction with an if clause. We will definitely not keep this, what
  we will do instead is up for debate".
- **Names:** `EndpointBuilder` collides with ASP.NET Core's. `Declare`, the general override of an endpoint declaration, was a placeholder.
- **`DoNotQueueTeventsFor` on the builder is `UnqueuedPeers` in the declaration:** two names for one thing.
- **Parked ideas:** a description of what a system's endpoints exchange that is data alone and references no assembly with tessages, which Magnus
  required, and a model in which a declaration names its database and the environment says where it is.

**How to apply:** don't propose undoing a decision without a new reason, and don't start on the open ones without Magnus. Words for all this:
[[words-magnus-rejected-in-tessaging]].
