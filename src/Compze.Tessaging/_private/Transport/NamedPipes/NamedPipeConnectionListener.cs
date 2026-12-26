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
      //The loop must close the instance that it hasn't yet passed to serveConnection, also when a failure ends the loop.
      try
      {
         while(!_cancellationSource.IsCancellationRequested)
         {
            try
            {
               //Windows documents one failure of this wait that concerns only a single client. If a client connects to an
               //instance and closes its end before the instance starts to wait, that is, between CreateListeningInstance and this
               //call, ConnectNamedPipe fails with ERROR_NO_DATA, and .NET throws an IOException. Like every failure that ends the
               //loop, that stops the endpoint. It has never been observed. If it is, skip the client, as the TCP listener skips a
               //connection that was reset before it was accepted (TcpConnection.AcceptSkippingResetConnectionsAsync).
               await instance.WaitForConnectionAsync(_cancellationSource.Token).caf();
            }
#pragma warning disable CA1031 //The filter limits this to when the listener is stopping. The cancelled wait or the disposed listener is then how the stop ends the loop, and not a failure.
            catch(Exception) when(_cancellationSource.IsCancellationRequested)
#pragma warning restore CA1031
            {
               return;
            }

            //The callback serves the accepted connection in a task of its own, and the loop continues at once with the next one.
            //This instance never waits for a handler, so every listening instance can accept, even when many clients connect at
            //the same time.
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
