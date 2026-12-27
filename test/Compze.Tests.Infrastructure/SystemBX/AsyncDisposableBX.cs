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
#pragma warning disable CA1031 //The specification asserts on the exception that the disposal throws, whatever it is.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            return failure;
         }
      }
   }
}
