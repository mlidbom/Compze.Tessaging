namespace Compze.Tests.Infrastructure;

public sealed class AssemblyFinalizerFixture : IDisposable
{
   public void Dispose()
   {
      GC.Collect();
      GC.WaitForPendingFinalizers();
   }
}
