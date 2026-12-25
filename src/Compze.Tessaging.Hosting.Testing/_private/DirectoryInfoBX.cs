using Compze.Threading.Tasks;

namespace Compze.Tessaging.Hosting.Testing._private;

static class DirectoryInfoBX
{
   static readonly TimeSpan ReleaseTimeout = TimeSpan.FromSeconds(10);
   static readonly TimeSpan PauseBetweenAttempts = TimeSpan.FromMilliseconds(50);
   const int SharingViolation = unchecked((int)0x80070020);
   const int LockViolation = unchecked((int)0x80070021);

   extension(DirectoryInfo @this)
   {
      internal async Task DeleteOnceReleasedAsync(TimeProvider clock)
      {
         var start = clock.GetTimestamp();
         while(true)
         {
            try
            {
               @this.Delete(recursive: true);
               return;
            }
            catch(Exception exception) when(IsFileInUse(exception))
            {
               if(clock.GetElapsedTime(start) >= ReleaseTimeout)
                  throw new IOException($"""
                                         Couldn't delete the directory {@this.FullName} in {ReleaseTimeout}: a process still holds one of its files.
                                         {FileHolders.Describe(@this)}
                                         """, exception);
            }
            await Task.Delay(PauseBetweenAttempts, clock).caf();
         }

         static bool IsFileInUse(Exception exception) => exception is UnauthorizedAccessException or IOException { HResult: SharingViolation or LockViolation };
      }
   }
}
