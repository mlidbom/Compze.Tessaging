using System.Text.Json;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Transport.Advertisement;

///<summary>Executes endpoint-discovery queries against a remote endpoint: serializes the query in the fixed discovery format<br/>
/// (<see cref="EndpointInformationQuerySerializer"/>) and sends it through the endpoint transport client — one implementation for every<br/>
/// protocol, since the protocol difference lives entirely in <see cref="IEndpointTransportClient"/>.</summary>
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

   ///<summary>Deserializes what the process at <paramref name="address"/> answered. An answer that isn't valid is the failure of the process that gave it, as an invalid<br/>
   /// frame is: it says nothing of any other process, so it must not end the discovery of all of them.</summary>
   static TResult DeserializeAnswer<TResult>(string json, EndpointAddress address) where TResult : class
   {
      try { return EndpointInformationQuerySerializer.DeserializeResult<TResult>(json) ?? throw new JsonException("The answer is null."); }
      catch(Exception invalid) when(invalid is JsonException or ArgumentException) //What the serializer throws, and what the answer's own types throw as their constructors assert what they need.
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
