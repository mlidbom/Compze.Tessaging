---
name: what-the-2026-restructurings-decided-and-left-open
description: "Magnus's decisions behind the structure of Tessaging's namespaces, registrars and endpoint declarations, and what he left open, such as the contradiction in the transaction markers. Read before restructuring or renaming anything there"
metadata:
  type: project
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

These decisions are from the restructurings of July 2026. They were taken over from Compze on 2026-12-24 and compared with the code then. The code
policies in `test/Compze.Tessaging.Tests.CodePolicies` enforce most of the first part.

**Decided:**
- **A namespace with `_internal` in it contains what another of our libraries uses, and one with `_private` contains what none of them uses.** Both go
  below the concept they belong to. All other namespaces contain only public types.
- **Fine-grained namespaces stay.** Magnus reverted a bulk move of the tessage types into the root namespace: "do NOT remove fine grained namespaces
  with well defined purposes and plop everything into the root namespace."
- **A test project with neither Internals nor InternalSpecifications in its name gets no `InternalsVisibleTo`.** White-box specifications go in
  Compze.Tessaging.InternalSpecifications.
- **An exception type is public only when a consumer can catch it and recover.**
- **Handlers are registered according to how the tessage is sent,** on the bus or by a typermedia navigator, not according to whether it has a result.
- **TessageBus and Typermedia don't depend on each other,** and hosting knows nothing of either.
- **An endpoint declaration specifies what the endpoint is, and the environment specifies how it is deployed.** Read
  `src/Compze.Hosting/dev_docs/hosting.md` first, then `src/Compze.Tessaging/dev_docs/endpoint-declarations.md`.
- **An unqueued peer misses what is published until the publisher can deliver to it,** even if it is discovered but not connected yet. In July 2026 it
  was undecided whether the publisher should wait for the connection instead. The design that Magnus gave his go on 2026-12-04 solves it differently:
  `OnDeliveryStartedOrResumedFrom` notifies the subscriber when delivery starts, and the subscriber then reads the publisher's state again. See
  [Compze tells a subscriber when delivery from a publisher starts or resumes](cloyt:topic?id=58d89563372f43d78778da4e6f35c529).
- **`EndpointBuilder` keeps its sname,** although ASP.NET Core has a type of the same sname. Magnus decided it on 2026-12-26, on
  [Naming cleanup 4: the odd public snames, for you to decide](cloyt:topic?id=1fc3fa18fb3c4bd5b3e188f8d8949ab4).
- **`DoNotQueueTeventsFor` on the builder and `UnqueuedPeers` in the declaration both stay.** Magnus decided it on 2026-12-20, on
  [Public renames, group 4: peers, discovery and readiness](cloyt:topic?id=5b7cd4ea60234bc3bef8d840edf033f0).

**Left open. All of it is public API, so Magnus decides:**
- **The transaction markers contradict each other.** A strictly local tommand must be sent within a transaction but can't be sent remotely from one,
  and `TessageTypeInspector` exempts it. Magnus: "papering over a design contradiction with an if clause. We will definitely not keep this, what we
  will do instead is up for debate".
- **Names:** `Declare`, the general override of an endpoint declaration, was a placeholder.
- **Postponed ideas:** a description of what a system's endpoints exchange that contains only data and references no assembly with tessages, which
  Magnus required, and a model in which a declaration names its database and the environment specifies its location.

**How to apply:** don't propose reversing a decision without a new reason, and don't start on the open ones without Magnus. For the words to use, see
[[words-magnus-rejected-in-tessaging]].
