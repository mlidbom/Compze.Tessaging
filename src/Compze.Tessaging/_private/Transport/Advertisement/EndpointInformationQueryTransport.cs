using System.Text.Json;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Transport.Advertisement;

class EndpointInformationQueryTransport : IEndpointInformationQueryTransport
{
   readonly IEndpointTransportClient _transportClient;
   readonly ITypeMap _typeMap;

   internal EndpointInformationQueryTransport(IEndpointTransportClient transportClient, ITypeMap typeMap)
   {
      _transportClient = transportClient;
      _typeMap = typeMap;
   }

   public async Task<TResult> GetAsync<TResult>(ITuery<TResult> query, EndpointAddress address, CancellationToken cancellationToken = default) where TResult : class
   {
      var responseJson = await _transportClient.SendAsync(CreateRequest(query), address, cancellationToken).caf();
      return DeserializeAnswer<TResult>(responseJson, address);
   }

   public TResult Get<TResult>(ITuery<TResult> query, EndpointAddress address, CancellationToken cancellationToken = default) where TResult : class =>
      DeserializeAnswer<TResult>(_transportClient.Send(CreateRequest(query), address, cancellationToken), address);

   static TResult DeserializeAnswer<TResult>(string json, EndpointAddress address) where TResult : class
   {
      try { return EndpointInformationQuerySerializer.DeserializeResult<TResult>(json) ?? throw new JsonException("The response is null."); }
      catch(Exception invalid) when(invalid is JsonException or ArgumentException) //The serializer throws a JsonException. The constructors of the result's types throw an ArgumentException if a value that they require is missing.
      {
         throw PeerExchangeFailedException.FromInvalidReply(address, invalid);
      }
   }

   TransportRequest CreateRequest<TResult>(ITuery<TResult> query) where TResult : class =>
      new(TransportRequestKind.EndpointDiscoveryQuery,
          TessageId.New(),
          _typeMap.GetId(query.GetType()),
          EndpointInformationQuerySerializer.SerializeQuery(query));
}
