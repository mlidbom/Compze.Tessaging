using Compze.DbPool;
using Compze.Internals.Testing;

namespace Compze.Tests.Infrastructure.Matrix;

public static class PerformanceTestDatabases
{
   //review-naming: PerformanceTestDatabases and its CommitDurability, chosen by Claude, 2026-12-14.

   public static CommitDurability CommitDurability => TestEnv.PerformanceTimingAssertionsEnabled ? CommitDurability.Full : CommitDurability.Fastest;
}
