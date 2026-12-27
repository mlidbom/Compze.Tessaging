using System.Globalization;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging._private.Transport.NamedPipes;

static class NamedPipeAddress
{
   const string Scheme = "compze.pipe";

   const string UnversionedPrefix = "Compze.";

   static readonly string VersionedPrefix = $"{UnversionedPrefix}v{ExchangeFraming.Version}.";

   public static string CreateUniquePipeName() => $"{VersionedPrefix}{Guid.NewGuid():N}";

   public static EndpointAddress CreateLocalAddressForPipe(string pipeName) => new(new Uri($"{Scheme}://localhost/{pipeName}"));

   public static string GetPipeName(EndpointAddress address)
   {
      Argument.Assert(address.Uri.Scheme == Scheme);
      return address.Uri.AbsolutePath.Trim('/');
   }

   internal static int? FindServerProtocolVersion(string pipeName)
   {
      if(!pipeName.StartsWithOrdinal(UnversionedPrefix)) return null;
      var suffix = pipeName[UnversionedPrefix.Length..];
      if(Guid.TryParseExact(suffix, "N", out _)) return 1;

      return suffix.Split('.', count: 2) is [['v', .. var version], { Length: > 0 }] &&
             int.TryParseInvariant(version, NumberStyles.None, out var versionNumber)
                ? versionNumber
                : null;
   }

   internal static bool Exists(string pipeName)
   {
      if(!pipeName.StartsWithOrdinal(VersionedPrefix) || !Guid.TryParseExact(pipeName[VersionedPrefix.Length..], "N", out _))
         return false;
      if(OperatingSystem.IsWindows())
         return Directory.EnumerateFiles(@"\\.\pipe\", pipeName).Any();

      //NamedPipeServerStream binds a relative name as CoreFxPipe_<name> in the runtime's temporary directory.
      try { _ = File.GetAttributes(Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + pipeName)); }
      catch(FileNotFoundException) { return false; }
      catch(DirectoryNotFoundException) { return false; }
      return true;
   }
}
