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
            if(!NamedPipeAddress.Exists(pipeName)) throw new NoServerAtAddressException($"No process listens at {address}: there is no named pipe for version {ExchangeFraming.Version} of the transport protocol.");
            //review: On Linux, NamedPipeClientStream.Connect throws a SocketException for every error but those that mean that nothing listens, such as
            //   SocketError.AccessDenied for the pipe of another user's process, where Windows throws an UnauthorizedAccessException. It reaches the caller as it
            //   is, although HandlerUnavailableException promises an IOException when no process could be reached, and ClientConnection.CanReconnect allows
            //   one more connection after it, which it doesn't after an UnauthorizedAccessException. From .NET's source, not seen.
            try
            {
               pipe.Connect(ConnectionAttemptTimeoutMilliseconds);
               return OperatingSystem.IsWindows() ? new OverlappedPipeStream(pipe) : pipe;
            }
            catch(TimeoutException) { cancellationToken.ThrowIfCancellationRequested(); }
         }
      }
      catch //This only releases the pipe and rethrows. The pipe was never returned to the caller, so nothing else would dispose it.
      {
         pipe.Dispose();
         throw;
      }
   }
}
