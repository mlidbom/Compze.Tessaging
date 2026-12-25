using Xunit;

namespace Compze.Tests.Infrastructure;

public abstract class UniversalTestBase : IDisposable, IAsyncLifetime
{
   public void Dispose() => DisposeInternal();

   public async ValueTask InitializeAsync() => await InitializeAsyncInternal();

   public async ValueTask DisposeAsync()
   {
      Dispose();
      await DisposeAsyncInternal();
   }

   protected virtual void DisposeInternal() {}
   protected virtual async Task InitializeAsyncInternal() => await Task.CompletedTask;
   protected virtual async Task DisposeAsyncInternal() => await Task.CompletedTask;
}
