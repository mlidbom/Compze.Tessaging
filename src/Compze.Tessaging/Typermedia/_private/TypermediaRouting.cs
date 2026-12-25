using Compze.Tessaging._private.Transport;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging.Typermedia._private;

static class TypermediaRoutingRegistrar
{
   internal static IComponentRegistrar TypermediaRouting(this IComponentRegistrar registrar)
      => registrar.Register(TypermediaLoopback.RegisterWith)
                  .Register(_private.TypermediaRouting.RegisterWith);
}

class TypermediaRouting : ITypermediaRouting
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<ITypermediaRouting>().CreatedBy(
            (EndpointId endpointId, IHandlerAvailability handlerAvailability, ITypermediaTransport transport, TypermediaLoopback loopback, TessageHandlerMap handlerMap)
               => new TypermediaRouting(endpointId, new RemoteTypermediaRouting(handlerAvailability.CreateTypermediaRouteWait, transport, ConnectionLog.ForEndpoint), loopback, handlerMap)));

   readonly EndpointId _endpointId;
   readonly RemoteTypermediaRouting _remote;
   readonly TypermediaLoopback _loopback;
   readonly TessageHandlerMap _handlerMap;

   TypermediaRouting(EndpointId endpointId, RemoteTypermediaRouting remote, TypermediaLoopback loopback, TessageHandlerMap handlerMap)
   {
      _endpointId = endpointId;
      _remote = remote;
      _loopback = loopback;
      _handlerMap = handlerMap;
   }

   public async Task PostAsync(IRemotableTypermediaTommand tommand, RemoteCallLifetime call)
   {
      if(IsExecutedLocally(tommand))
         await _loopback.PostAsync(tommand, call).caf();
      else
         await _remote.PostAsync(tommand, call).caf();
   }

   public async Task<TTommandResult> PostAsync<TTommandResult>(IRemotableTypermediaTommand<TTommandResult> typermediaTommand, RemoteCallLifetime call) where TTommandResult : class =>
      IsExecutedLocally(typermediaTommand)
         ? await _loopback.PostAsync(typermediaTommand, call).caf()
         : await _remote.PostAsync(typermediaTommand, call).caf();

   public async Task<TTueryResult> GetAsync<TTueryResult>(IRemotableTuery<TTueryResult> tuery, RemoteCallLifetime call) where TTueryResult : class =>
      IsExecutedLocally(tuery)
         ? await _loopback.GetAsync(tuery, call).caf()
         : await _remote.GetAsync(tuery, call).caf();

   public void Post(IRemotableTypermediaTommand tommand, RemoteCallLifetime call)
   {
      if(IsExecutedLocally(tommand))
         _loopback.Post(tommand, call);
      else
         _remote.Post(tommand, call);
   }

   public TTommandResult Post<TTommandResult>(IRemotableTypermediaTommand<TTommandResult> typermediaTommand, RemoteCallLifetime call) where TTommandResult : class =>
      IsExecutedLocally(typermediaTommand)
         ? _loopback.Post(typermediaTommand, call)
         : _remote.Post(typermediaTommand, call);

   public TTueryResult Get<TTueryResult>(IRemotableTuery<TTueryResult> tuery, RemoteCallLifetime call) where TTueryResult : class =>
      IsExecutedLocally(tuery)
         ? _loopback.Get(tuery, call)
         : _remote.Get(tuery, call);

   bool IsExecutedLocally(ITypermediaTessage tessage)
   {
      var hasLocalHandler = _handlerMap.HasTommandOrTueryHandler(tessage.GetType());
      if(tessage is not IEndpointAddressedTypermediaTessage addressedTessage) return hasLocalHandler;
      if(addressedTessage.Endpoint != _endpointId) return false;
      return hasLocalHandler ? true : throw NoHandlerForTypermediaTypeException.FromSendingEndpointWithoutHandler(tessage.GetType(), _endpointId);
   }
}
