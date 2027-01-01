using Compze.TypeIdentifiers;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;

namespace Compze.Tessaging.Typermedia._private;

static class TypermediaTransportRegistrar
{
   internal static IComponentRegistrar TypermediaTransport(this IComponentRegistrar registrar)
      => registrar.RegisterEndpointInformationQueryTransportIfMissing()
                  .Register(_private.TypermediaTransport.RegisterWith);
}

class TypermediaTransport : ITypermediaTransport
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<ITypermediaTransport>()
                                     .CreatedBy((IEndpointTransportClient transportClient, TypermediaSerializer serializer, ITypeMap typeMap) => new TypermediaTransport(transportClient, new TypermediaRequests(serializer, typeMap))));

   readonly IEndpointTransportClient _transportClient;
   readonly TypermediaRequests _requests;

   TypermediaTransport(IEndpointTransportClient transportClient, TypermediaRequests requests)
   {
      _transportClient = transportClient;
      _requests = requests;
   }

   public async Task<TResult> GetAsync<TResult>(IRemotableTuery<TResult> tuery, RequestDestination destination, RemoteCallLifetime call) where TResult : class
      => _requests.DeserializeResult(tuery, await SendAsync(TransportRequestKind.TypermediaTuery, tuery, destination, call).caf());

   public async Task<TResult> PostAsync<TResult>(IRemotableTypermediaTommand<TResult> command, RequestDestination destination, RemoteCallLifetime call) where TResult : class
      => _requests.DeserializeResult(command, await SendAsync(TransportRequestKind.TypermediaTommandWithResult, command, destination, call).caf());

   public async Task PostAsync(IRemotableTypermediaTommand command, RequestDestination destination, RemoteCallLifetime call)
      => await SendAsync(TransportRequestKind.TypermediaVoidTommand, command, destination, call).caf();

   public TResult Get<TResult>(IRemotableTuery<TResult> tuery, RequestDestination destination, RemoteCallLifetime call) where TResult : class
      => _requests.DeserializeResult(tuery, Send(TransportRequestKind.TypermediaTuery, tuery, destination, call));

   public TResult Post<TResult>(IRemotableTypermediaTommand<TResult> command, RequestDestination destination, RemoteCallLifetime call) where TResult : class
      => _requests.DeserializeResult(command, Send(TransportRequestKind.TypermediaTommandWithResult, command, destination, call));

   public void Post(IRemotableTypermediaTommand command, RequestDestination destination, RemoteCallLifetime call)
      => Send(TransportRequestKind.TypermediaVoidTommand, command, destination, call);

   async Task<string> SendAsync(TransportRequestKind kind, ITypermediaTessage tessage, RequestDestination destination, RemoteCallLifetime call) =>
      await _transportClient.SendAsync(_requests.CreateRequest(kind, tessage, call.Budget), destination, call.Token).caf();

   string Send(TransportRequestKind kind, ITypermediaTessage tessage, RequestDestination destination, RemoteCallLifetime call) =>
      _transportClient.Send(_requests.CreateRequest(kind, tessage, call.Budget), destination, call.Token);
}
