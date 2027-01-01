using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.TessageTypes;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.Typermedia._private;

sealed class RemoteTypermediaRouting : ITypermediaRouting
{
   readonly Func<ITypermediaTessage, ITypermediaRouteWait> _createRouteWait;
   readonly ITypermediaTransport _transport;
   readonly ConnectionLog _log;

   internal RemoteTypermediaRouting(Func<ITypermediaTessage, ITypermediaRouteWait> createRouteWait, ITypermediaTransport transport, ConnectionLog log)
   {
      _createRouteWait = createRouteWait;
      _transport = transport;
      _log = log;
   }

   public async Task PostAsync(IRemotableTypermediaTommand tommand, RemoteCallLifetime call) =>
      await CreateSend(tommand, call).SendTommandAsync(async destination =>
      {
         await _transport.PostAsync(tommand, destination, call).caf();
         return unit;
      }).caf();

   public async Task<TTommandResult> PostAsync<TTommandResult>(IRemotableTypermediaTommand<TTommandResult> typermediaTommand, RemoteCallLifetime call) where TTommandResult : class =>
      await CreateSend(typermediaTommand, call).SendTommandAsync(destination => _transport.PostAsync(typermediaTommand, destination, call)).caf();

   public async Task<TTueryResult> GetAsync<TTueryResult>(IRemotableTuery<TTueryResult> tuery, RemoteCallLifetime call) where TTueryResult : class =>
      await CreateSend(tuery, call).SendTueryAsync(destination => _transport.GetAsync(tuery, destination, call)).caf();

   public void Post(IRemotableTypermediaTommand tommand, RemoteCallLifetime call) =>
      CreateSend(tommand, call).SendTommand(destination =>
      {
         _transport.Post(tommand, destination, call);
         return unit;
      });

   public TTommandResult Post<TTommandResult>(IRemotableTypermediaTommand<TTommandResult> typermediaTommand, RemoteCallLifetime call) where TTommandResult : class =>
      CreateSend(typermediaTommand, call).SendTommand(destination => _transport.Post(typermediaTommand, destination, call));

   public TTueryResult Get<TTueryResult>(IRemotableTuery<TTueryResult> tuery, RemoteCallLifetime call) where TTueryResult : class =>
      CreateSend(tuery, call).SendTuery(destination => _transport.Get(tuery, destination, call));

   WaitingTypermediaSend CreateSend(ITypermediaTessage tessage, RemoteCallLifetime call) => new(tessage.GetType(), _createRouteWait(tessage), call, _log);
}
