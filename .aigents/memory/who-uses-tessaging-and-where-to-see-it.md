---
name: who-uses-tessaging-and-where-to-see-it
description: "Where to read how Tessaging is used: its pages on compze.net, which are in this repository, and the code of Cloyt, Deskmancer and JAStudio, with what each uses"
metadata:
  type: reference
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

- **The published documentation** has been in this repository since 2026-12-25, in the project `website/Compze.Tessaging.Website`, each page with its
  compiled sample beside it. Each release publishes it on compze.net. `README.md` says how to check the pages and publish a correction. Terms in
  Concepts are changed in the repository mlidbom/Compze.Website.
- **Cloyt** (`C:/Dev/Cloyt`) uses nearly everything, on SQL Server and PostgreSQL, with real stored data.
- **Deskmancer** (`C:/Dev/Deskmancer`) uses best-effort endpoints and typermedia between processes on one machine, without a database. See
  `Deskmancer/ExternalObservation` and `Deskmancer.RealWindowsDriver`. `Deskmancer.Events/README.md` explains its tevent hierarchy.
- **JAStudio** (`C:/Dev/JAStudio`) uses tevents within one process, without an endpoint. The hierarchy is in `src/JAStudio.Core/Note/Tevents`, what
  JAStudio composes is in `src/JAStudio.Core/AppBootStrapper.cs`, and the reasons are in
  `dev_docs/taggregates/shared/the-structure-of-the-notes-tevents.md`.

**How to apply:** look here before judging whether a change to the public API harms anyone, or how something is really used. Changing a consumer's
code is its head's work.
