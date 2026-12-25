using Compze.DbPool;
using Compze.Internals.Testing;

namespace Compze.Tests.Infrastructure.Matrix;

public static class PerformanceTestDatabases
{
   public static CommitDurability CommitDurability => TestEnv.PerformanceTimingAssertionsEnabled ? CommitDurability.Full : CommitDurability.Fastest;
}
