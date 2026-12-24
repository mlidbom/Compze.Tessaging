using Compze.Threading.Tasks;

namespace Compze.Tessaging.Hosting.Testing._private;

static class DirectoryInfoBX
{
   ///<summary>How long to wait for a program to let go of a file. On a busy machine a virus scanner has held a file just written for seconds.</summary>
   static readonly TimeSpan ReleaseTimeout = TimeSpan.FromSeconds(10);
   static readonly TimeSpan PauseBetweenAttempts = TimeSpan.FromMilliseconds(50);
   const int SharingViolation = unchecked((int)0x80070020);
   const int LockViolation = unchecked((int)0x80070021);

   extension(DirectoryInfo @this)
   {
      ///<summary>Deletes the directory with everything in it. While a program holds one of its files open, as on Windows a virus scanner can for a<br/>
      /// moment, tries again for <see cref="ReleaseTimeout"/> on <paramref name="clock"/>, then throws an <see cref="IOException"/> that names<br/>
      /// each file left, with the processes that hold it.</summary>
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
