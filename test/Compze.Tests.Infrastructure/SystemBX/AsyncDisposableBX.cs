namespace Compze.Tests.Infrastructure.SystemBX;

public static class AsyncDisposableBX
{
   extension(IAsyncDisposable @this)
   {
      public async Task<Exception?> DisposeAndCaptureFailureAsync()
      {
         try
         {
            await @this.DisposeAsync();
            return null;
         }
#pragma warning disable CA1031 //What the disposal threw is the specification's subject.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            return failure;
         }
      }
   }
}
