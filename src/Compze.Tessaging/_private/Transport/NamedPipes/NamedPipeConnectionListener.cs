using System.IO.Pipes;
using Compze.Internals.Contracts;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging._private.Transport.NamedPipes;

sealed class NamedPipeConnectionListener : IConnectionListener
{
   const int ListeningInstanceCount = 4;

   readonly ITaskRunner _taskRunner;
   readonly string _pipeName = NamedPipeAddress.CreateUniquePipeName();
   readonly CancellationTokenSource _cancellationSource = new();
   Task[]? _listenerLoops;

   internal NamedPipeConnectionListener(ITaskRunner taskRunner) => _taskRunner = taskRunner;

   public EndpointAddress Address => NamedPipeAddress.CreateLocalAddressForPipe(_pipeName);

   public void StartListening(Action<Stream> serveConnection)
   {
      State.Assert(_listenerLoops is null);
      _listenerLoops = [..Enumerable.Range(0, ListeningInstanceCount).Select(_ => StartListenerLoopAsync(serveConnection))];
   }

   Task StartListenerLoopAsync(Action<Stream> serveConnection)
   {
      var listenerLoop = ListenerLoopAsync(CreateListeningInstance(), serveConnection);
      return _taskRunner.RunAsync($"Accepting connections on the pipe {_pipeName}", () => listenerLoop);
   }

   public async Task StopListeningAsync()
   {
      if(_listenerLoops is not {} listenerLoops) return;
      _listenerLoops = null;
      await _cancellationSource.CancelAsync().caf();
      await Task.WhenAll(listenerLoops).caf();
   }

   public async ValueTask DisposeAsync()
   {
      await StopListeningAsync().caf();
      _cancellationSource.Dispose();
   }

   async Task ListenerLoopAsync(NamedPipeServerStream instance, Action<Stream> serveConnection)
   {
      //The instance not yet passed to serveConnection is the loop's to close, also when the loop ends on a failure.
      try
      {
         while(!_cancellationSource.IsCancellationRequested)
         {
            try
            {
               //Windows documents one failure of this wait that concerns one client alone: a client that connects to an instance
               //and closes its end before the instance waits, here between CreateListeningInstance and this call, fails
               //ConnectNamedPipe with ERROR_NO_DATA, which .NET throws as an IOException. It stops the endpoint, as every failure
               //that ends the loop does. Never seen. If it is, skip it as the TCP listener skips its counterpart, a connection
               //reset before it was accepted (TcpConnection.AcceptSkippingResetConnectionsAsync).
               await instance.WaitForConnectionAsync(_cancellationSource.Token).caf();
            }
#pragma warning disable CA1031 //The filter makes this narrow: only while stopping — the canceled wait / disposed listener is the shutdown signal itself, not a failure.
            catch(Exception) when(_cancellationSource.IsCancellationRequested)
#pragma warning restore CA1031
            {
               return;
            }

            //Pass the accepted connection to the callback to be served on its own task and loop back at once to accept the next: this
            //instance never blocks on a handler, so every listening instance stays ready to accept even under a burst of clients.
            var accepted = instance;
            instance = CreateListeningInstance();
            serveConnection(accepted);
         }
      }
      finally { await instance.DisposeAsync().caf(); }
   }

   NamedPipeServerStream CreateListeningInstance() =>
      new(_pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
}
