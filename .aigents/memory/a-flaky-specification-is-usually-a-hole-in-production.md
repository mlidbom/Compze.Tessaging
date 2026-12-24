---
name: a-flaky-specification-is-usually-a-hole-in-production
description: "Magnus's stance on Tessaging's flakes: a gift that shows a real hole, fixed in the code, never by tuning timeouts or flags. With the holes found that way in 2026, as places to look first"
metadata:
  type: feedback
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

Magnus, 2026-07: flaky specifications of Tessaging are stress tests that show holes in production code. Specifications stay realistic, and the code
is made reliable under any realistic conditions. Never fix one by tuning a timeout or a flag.

**Why:** it has held each time. What the flakes of 2026 turned out to be, and where to look first:

- **Every thread-pool thread was waiting.** On a runner with few processors, a few synchronous waits, one of them in a database driver, held all the
  pool's workers. It passed 200 times here and failed in CI, one run in nine. Hence `test/Compze.Tessaging.IntegrationSpecifications/WithEveryThreadPoolThreadHeld`,
  which CI runs in a step of its own.
- **Our own close, taken for a failure.** Closing a TCP connection just as a read on it begins makes the read fail with an exception that nobody had
  listed, and the endpoint stopped fatally. Record that we close before closing. Never infer it from the shape of an exception.
- **Our own cancellation, taken for a failure.** On Windows, a read or a write of a socket that is cancelled just as it begins can fail as on a broken
  connection, with `SocketException` 995, instead of an `OperationCanceledException`: about one in 7,000 of those cancelled at that moment. The endpoint
  stopped fatally. Go by the token, never by the exception.
- **A peer known, and not yet connected.** Being discovered comes before being connected. A specification that waits for the first and needs the second
  fails now and then: with `DoNotQueueTeventsFor` a tevent in between is dropped, and the
  subscriber is told once delivery starts: [[what-the-2026-restructurings-decided-and-left-open]].
- **A thread of lower than normal priority, on a machine whose processors are all busy.** Windows then gives it a processor only about every
  2.5 seconds, and `Thread.Start` waits until the new thread runs. Starting two send loops one after the other took 5 seconds, and a forced
  stop that waited for them failed. To reproduce such a wait, pin the test process to one processor and keep that busy with a few
  spinning threads. SQL Server's `system_health` session has the machine's processor load by the minute, and every deadlock, for days back.
- **A synchronous call within an asynchronous one.** Connecting a Windows named pipe is one, and holds a
  thread-pool thread while it waits.

**How to apply:** read the failure and find the state that makes it possible, before anything else. Then write a specification that makes that state
happen every time, as `When_an_endpoint_serving_over_TCP_closes_a_superseded_connection_as_a_read_on_it_starts` and
`When_an_endpoint_serving_over_TCP_stops` do.
