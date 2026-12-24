using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.TessageTypes;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.Typermedia._private;

///<summary>Sends every typermedia tessage to the one endpoint whose advertisement handles its type, on the typermedia transport. An<br/>
/// <see cref="IEndpointAddressedTypermediaTessage"/> goes to the endpoint it is addressed to and to no other, whichever endpoints<br/>
/// serve its type. Every send is a <see cref="WaitingTypermediaSend"/>, which waits for that endpoint<br/>
/// to be connected, also while a new process replaces its current one.</summary>
///<remarks>It is all the routing of a <see cref="Client.TypermediaClient"/>, and an endpoint's <see cref="TypermediaRouting"/> sends through it what the endpoint<br/>
/// doesn't execute itself. So both send, wait and send again in the same way.</remarks>
sealed class RemoteTypermediaRouting : ITypermediaRouting
{
   readonly Func<ITypermediaTessage, ITypermediaRouteWait> _createRouteWait;
   readonly ITypermediaTransport _transport;
   readonly ConnectionLog _log;

   ///<param name="createRouteWait">Creates the waiting, for one call, for the connected endpoint that its tessage goes to.</param>
   ///<param name="transport">Sends to the endpoint found.</param>
   ///<param name="log">Logs that a connection was lost while a call was on its way.</param>
   internal RemoteTypermediaRouting(Func<ITypermediaTessage, ITypermediaRouteWait> createRouteWait, ITypermediaTransport transport, ConnectionLog log)
   {
      _createRouteWait = createRouteWait;
      _transport = transport;
      _log = log;
   }

   public async Task PostAsync(IRemotableTypermediaTommand tommand, RemoteCallLifetime call) =>
      await CreateSend(tommand, call).SendTommandAsync(async address =>
      {
         await _transport.PostAsync(tommand, address, call).caf();
         return unit;
      }).caf();

   public async Task<TTommandResult> PostAsync<TTommandResult>(IRemotableTypermediaTommand<TTommandResult> typermediaTommand, RemoteCallLifetime call) where TTommandResult : class =>
      await CreateSend(typermediaTommand, call).SendTommandAsync(address => _transport.PostAsync(typermediaTommand, address, call)).caf();

   public async Task<TTueryResult> GetAsync<TTueryResult>(IRemotableTuery<TTueryResult> tuery, RemoteCallLifetime call) where TTueryResult : class =>
      await CreateSend(tuery, call).SendTueryAsync(address => _transport.GetAsync(tuery, address, call)).caf();

   public void Post(IRemotableTypermediaTommand tommand, RemoteCallLifetime call) =>
      CreateSend(tommand, call).SendTommand(address =>
      {
         _transport.Post(tommand, address, call);
         return unit;
      });

   public TTommandResult Post<TTommandResult>(IRemotableTypermediaTommand<TTommandResult> typermediaTommand, RemoteCallLifetime call) where TTommandResult : class =>
      CreateSend(typermediaTommand, call).SendTommand(address => _transport.Post(typermediaTommand, address, call));

   public TTueryResult Get<TTueryResult>(IRemotableTuery<TTueryResult> tuery, RemoteCallLifetime call) where TTueryResult : class =>
      CreateSend(tuery, call).SendTuery(address => _transport.Get(tuery, address, call));

   WaitingTypermediaSend CreateSend(ITypermediaTessage tessage, RemoteCallLifetime call) => new(tessage.GetType(), _createRouteWait(tessage), call, _log);
}
