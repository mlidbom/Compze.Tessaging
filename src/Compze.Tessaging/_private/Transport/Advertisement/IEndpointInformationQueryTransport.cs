using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging._private.Transport.Advertisement;

interface IEndpointInformationQueryTransport
{
   Task<TResult> GetAsync<TResult>(ITuery<TResult> query, RequestDestination destination, CancellationToken cancellationToken = default) where TResult : class;

   TResult Get<TResult>(ITuery<TResult> query, RequestDestination destination, CancellationToken cancellationToken = default) where TResult : class;
}
