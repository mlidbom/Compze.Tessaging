---
name: what-a-short-lived-typermedia-client-costs
description: "Measured 2026-12-10: a program that starts, makes one typermedia call and ends takes about 360 ms, or 215 ms compiled ahead of time. And Magnus's rule that start-up time shapes no design until proven a real problem"
metadata:
  type: project
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

Measured on 2026-12-10 with a program that composes the pure typermedia client and sends one tuery to a running endpoint, while the machine was at 47 to
91% load, so roughly:

- **Compiled as it runs:** median 354 to 373 ms, of which 210 ms compiling 2,218 methods.
- **Published ReadyToRun:** median 203 to 231 ms, about 145 ms of it from Main to exit. What those 145 ms consist of was not examined.
- **A bare named pipe, without Compze:** 84 to 91 ms.

Settings of the JIT compiler saved at most 15 to 30 ms.

**These numbers are no reason to do anything.** Magnus, 2026-12-24, on
[Compze: a typermedia navigator behaves differently in an endpoint and in a TypermediaClient](cloyt:topic?id=442e484e549549c589260954adaea8ff): "No. Unless it
is proven that it is a real problem (and every single "it starts too slow" has proven nonsense") we do not spend time optimizing this."

**How to apply:** don't raise start-up time as an open question or a condition of a design, and don't measure or optimize it in advance.
