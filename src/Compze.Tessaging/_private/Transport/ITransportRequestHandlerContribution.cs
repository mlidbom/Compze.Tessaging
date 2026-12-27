namespace Compze.Tessaging._private.Transport;

interface ITransportRequestHandlerContribution
{
   IReadOnlyDictionary<TransportRequestKind, TransportRequestHandler> RequestHandlers { get; }
}
