---
paths:
  - "test/**/*.cs"
---

# Compze-Specific Test Conventions

For full BDD rationale and examples, see the [Compze.xUnitBDD package documentation](https://www.nuget.org/packages/Compze.xUnitBDD).

## Test Attributes (local test infrastructure)

| Attribute | Purpose |
| --- | --- |
| `[PCT]` | Pluggable Component Theory — runs the test for every configured component combination (SqlLayer × DIContainer × Transport). |
| `[Performance]` | Marks performance tests. |
| `[LongRunning]` | Marks long-running tests. |

## Pluggable Component Testing

- **Never write one test per pluggable component.** Use `[PCT]` + `UniversalTestBase` — it automatically
  tests all enabled combinations.
- Test methods take zero parameters; access the current combination via the static `TestEnv` class.
- **Anything reading `TestEnv`'s pluggable components (`TestEnv.DIContainer`, `MatrixEndpointHost.Create`,
  `CreateTestingContainerBuilder`, …) MUST run under a `[PCT]` attribute** — the components context exists only inside
  matrix-driven test cases. An `[XF]`/`[Fact]` test that accesses them fails in the test-class constructor with "There is
  no current MatrixCombination on this async context".

## Time: advance a clock, never wait in real time

- **A fact never waits in real time for a timeout, an interval or a grace period to pass.** The code under test waits on
  the `TimeProvider` its container registers. The fact registers a `FakeTimeProvider` and advances it. If a fact can't
  advance a wait, the code is changed to wait on its container's clock.
- **The one exception: it's proven that a fact on a `FakeTimeProvider` can't cover what it specifies.** Magnus,
  2026-12-19: "Unless it is proven that TimeProvider based tests are insufficient, we don't write tests that wait for 30
  seconds". The endpoint handover specifications had waited for 30-second timeouts, which took about 5 minutes of every CI
  job.
- **Advance the clock only once the wait has set its timer.** Code often determines how much time is left, and then waits
  for that long. If the clock is advanced between the two, the wait starts at the later time, on a clock that no longer
  advances, and never ends. So the fact first waits until the timer is set, as with
  `UnavailableEndpoints.CallerClock.AwaitTimedWaitAsync`, or `Clock.RunningFakeTimeProvider.AwaitTimerCreationAsync`,
  which detects only timers created after it is called. Make sure that it is that wait's own timer: a call's deadline sets
  one too.

## Base Class

- **Inherit from `UniversalTestBase`** when tests need lifecycle management — it provides `IDisposable` and `IAsyncLifetime` via protected virtual overrides.
- Override these protected virtual methods instead of implementing `IDisposable`/`IAsyncLifetime` directly:
  - `DisposeInternal()` — synchronous cleanup.
  - `InitializeAsyncInternal()` — async initialization (e.g., `await Host.StartAsync()`).
  - `DisposeAsyncInternal()` — async cleanup (e.g., `await Host.DisposeAsync()`).

## Integration Tests

- Create a `TestingEndpointHost`, register endpoints, start/stop in lifecycle methods:
  ```csharp
  protected override async Task InitializeAsyncInternal() => await _host.StartAsync();
  protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();
  ```
- Use an endpoint's `ServiceLocator` for resolving services: `endpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(...)`.
- Use `IThreadGate` for controlling concurrency timing: `gate.Close()`, `gate.Open()`, `gate.AwaitPassedThroughCountEqualTo(n)`.

## Performance Tests

- Performance tests are in `Compze.Tessaging.PerformanceSpecifications`.
- Use `TimeAsserter.Execute(action, iterations: N, maxTotal: duration)` for timed assertions.
- Use `EnvDivide()` / `EnvMultiply()` on thresholds to adjust for slow/instrumented machines.
- Warm up with `StopwatchBX.TimeExecution()` before measuring.
- Mark performance test projects with `[assembly: PerformanceAttribute]`.
- Test parallelization is disabled in performance test projects.

## Code Policy Tests

- Code policy tests are in `Compze.Tessaging.Tests.CodePolicies`.
- They are typically static classes with `[XF]` methods that scan assemblies for violations.
