using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Threading;

namespace Compze.Tessaging._private.Transport.FramedConnections;

class FramedConnectionEndpointTransportClient : IEndpointTransportClient, IAsyncDisposable
{
   readonly IConnectionOpener _opener;
   readonly ConnectionLog _log;
   readonly IMonitor _monitor = IMonitor.New();
   readonly Guid _clientInstanceId = Guid.NewGuid();
   readonly Dictionary<EndpointAddress, ClientConnection> _connections = new();
   ulong _connectionsOpened;
   bool _disposed;

   internal FramedConnectionEndpointTransportClient(IConnectionOpener opener, ConnectionLog log)
   {
      _opener = opener;
      _log = log;
   }

   public async Task<string> SendAsync(TransportRequest request, RequestDestination destination, CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var connection = GetConnection(destination.Address);
      var response = await connection.ExchangeAsync(request, destination, cancellationToken).caf();
      if(response == null && FindReplacementConnection(connection, destination.Address, cancellationToken) is {} replacement)
      {
         connection = replacement;
         response = await replacement.ExchangeAsync(request, destination, cancellationToken).caf();
      }
      return GetResult(response, connection, request, destination.Address, cancellationToken);
   }

   public string Send(TransportRequest request, RequestDestination destination, CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var connection = GetConnection(destination.Address);
      var response = connection.ExchangeSynchronously(request, destination, cancellationToken);
      if(response == null && FindReplacementConnection(connection, destination.Address, cancellationToken) is {} replacement)
      {
         connection = replacement;
         response = replacement.ExchangeSynchronously(request, destination, cancellationToken);
      }
      return GetResult(response, connection, request, destination.Address, cancellationToken);
   }

   ClientConnection GetConnection(EndpointAddress address) => _monitor.Locked(() => GetOrCreateConnection(address));

   ClientConnection? FindReplacementConnection(ClientConnection connection, EndpointAddress address, CancellationToken cancellationToken)
   {
      if(!connection.CanReconnect) return null;
      cancellationToken.ThrowIfCancellationRequested();
      return _monitor.Locked(() => GetOrCreateConnection(address, connection));
   }

   static string GetResult(TransportResponse? response, ClientConnection connection, TransportRequest request, EndpointAddress address, CancellationToken cancellationToken)
   {
      if(response != null) return response.GetResult(request, address.ToString());
      cancellationToken.ThrowIfCancellationRequested();
      throw connection.CreatePreSendFailure();
   }

   ClientConnection GetOrCreateConnection(EndpointAddress address, ClientConnection? retiredConnection = null)
   {
      if(_disposed) throw PeerExchangeFailedException.FromSendPreparationFailure($"Cannot send to {address} after the transport client was disposed.");
      if(_connections.TryGetValue(address, out var existing) && existing != retiredConnection) return existing;
      var connection = new ClientConnection(_opener, address, new ExchangeFraming.ClientIntroduction(_clientInstanceId, ++_connectionsOpened), retired => _monitor.Locked(() =>
      {
         if(_connections.GetValueOrDefault(address) == retired) _connections.Remove(address);
      }), _log);
      _connections[address] = connection;
      connection.Start();
      return connection;
   }

   public async ValueTask DisposeAsync()
   {
      var connections = _monitor.Locked(() =>
      {
         _disposed = true;
         var retiring = _connections.Values.ToArray();
         _connections.Clear();
         return retiring;
      });
      await Task.WhenAll(connections.Select(connection => connection.DisposeAsync().AsTask())).caf();
   }
}
