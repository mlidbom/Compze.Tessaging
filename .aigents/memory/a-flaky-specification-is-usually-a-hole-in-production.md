---
name: a-flaky-specification-is-usually-a-hole-in-production
description: "Magnus's position on Tessaging's flaky specifications: each is a gift that shows a real defect, to be fixed in the code, never by tuning timeouts or flags. Lists the defects found that way in 2026, as places to look first"
metadata:
  type: feedback
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

Magnus, 2026-07: flaky specifications of Tessaging are stress tests that show defects in production code. Specifications stay realistic, and the code
is made reliable under any realistic conditions. Never fix one by tuning a timeout or a flag.

**Why:** this has been true each time. The causes in 2026, and where to look first:

- **Every thread-pool thread was waiting.** On a runner with few processors, a few synchronous waits, one of them in a database driver, blocked the
  entire pool. The specification passed 200 times here and failed in one CI run in nine. Hence
  `test/Compze.Tessaging.IntegrationSpecifications/WithEveryThreadPoolThreadHeld`, which CI runs in a separate step.
- **Our own close, mistaken for a failure.** Closing a TCP connection just as a read on it begins makes the read fail with an exception that nobody
  had listed, and the endpoint stopped fatally. Before closing, record that we are closing. Never infer it from the kind of exception.
- **Our own cancellation, mistaken for a failure.** On Windows, a socket read or write that is cancelled just as it begins can fail as if the
  connection were broken, with `SocketException` 995, instead of an `OperationCanceledException`: about one in 7,000 of those cancelled at that
  moment. The endpoint stopped fatally. Check the token, never the exception.
- **A known peer that is not yet connected.** A peer is discovered before it is connected. A specification that waits for discovery but needs the
  connection fails intermittently: with `DoNotQueueTeventsFor` a tevent in between is dropped, and the subscriber is notified once delivery starts:
  [[what-the-2026-restructurings-decided-and-left-open]].
- **A thread with below-normal priority, on a machine whose processors are all busy.** Windows then schedules it only about every 2.5 seconds, and
  `Thread.Start` waits until the new thread runs. Starting two send loops one after the other took 5 seconds, and a forced stop that waited for them
  failed. To reproduce such a wait, pin the test process to one processor and keep that processor busy with a few spinning threads. SQL Server's
  `system_health` session has the machine's processor load by the minute, and every deadlock, for several days back.
- **A synchronous call within an asynchronous one.** Connecting a Windows named pipe is one, and blocks a thread-pool thread while it waits.

**How to apply:** before anything else, read the failure and find the state that makes it possible. Then write a specification that creates that state
every time, as `When_an_endpoint_serving_over_TCP_closes_a_superseded_connection_as_a_read_on_it_starts` and `When_an_endpoint_serving_over_TCP_stops`
do.
