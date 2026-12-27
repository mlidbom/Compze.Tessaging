namespace Compze.Tessaging._private.Transport;

delegate Task<string> TransportRequestHandler(TransportRequest request, RemoteCallLifetime? call, CancellationToken endpointForcedStop);
