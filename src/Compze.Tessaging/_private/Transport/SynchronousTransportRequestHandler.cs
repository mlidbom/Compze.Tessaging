namespace Compze.Tessaging._private.Transport;

delegate string SynchronousTransportRequestHandler(TransportRequest request, RemoteCallLifetime? call, CancellationToken endpointForcedStop);
