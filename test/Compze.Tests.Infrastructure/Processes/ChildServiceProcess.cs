using System.Diagnostics;

namespace Compze.Tests.Infrastructure.Processes;

public static class ChildServiceProcess
{
   public static Process Start(ProcessStartInfo startInfo)
   {
      // The measurements and the scope of the client's switch are in https://github.com/mlidbom/Compze/blob/main/dev_docs/synchronous-database-sockets-on-linux.md.
      startInfo.Environment.Remove("DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS");
      return Process.Start(startInfo)!;
   }
}
