using System.IO.Pipes;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging._private.Transport.NamedPipes;

sealed class NamedPipeConnectionOpener : IConnectionOpener
{
   const int ConnectionAttemptTimeoutMilliseconds = 250;

   public Stream OpenConnection(EndpointAddress address, CancellationToken cancellationToken)
   {
      var pipeName = NamedPipeAddress.GetPipeName(address);
      if(NamedPipeAddress.FindServerProtocolVersion(pipeName) is {} serverProtocolVersion && serverProtocolVersion != ExchangeFraming.Version)
         throw new ProtocolVersionMismatchException(localProtocolVersion: ExchangeFraming.Version, endpointProtocolVersion: serverProtocolVersion);

      var options = OperatingSystem.IsWindows() ? PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly : PipeOptions.CurrentUserOnly;
      var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, options);
      try
      {
         while(true)
         {
            if(!NamedPipeAddress.Exists(pipeName)) throw new NoServerAtAddressException($"No version {ExchangeFraming.Version} pipe at {address}.");
            try
            {
               pipe.Connect(ConnectionAttemptTimeoutMilliseconds);
               return OperatingSystem.IsWindows() ? new OverlappedPipeStream(pipe) : pipe;
            }
            catch(TimeoutException) { cancellationToken.ThrowIfCancellationRequested(); }
         }
      }
      catch //Resource cleanup, not handling: the pipe was never returned to the caller, so nothing else will dispose it.
      {
         pipe.Dispose();
         throw;
      }
   }
}
