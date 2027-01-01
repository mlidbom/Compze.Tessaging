using Compze.Tessaging._private.Transport;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia._private;

interface ITypermediaTransport
{
   Task<TResult> GetAsync<TResult>(IRemotableTuery<TResult> tuery, RequestDestination destination, RemoteCallLifetime call) where TResult : class;
   Task<TResult> PostAsync<TResult>(IRemotableTypermediaTommand<TResult> command, RequestDestination destination, RemoteCallLifetime call) where TResult : class;
   Task PostAsync(IRemotableTypermediaTommand command, RequestDestination destination, RemoteCallLifetime call);

   //The synchronous forms: each waits on the calling thread, and needs no thread-pool thread.
   TResult Get<TResult>(IRemotableTuery<TResult> tuery, RequestDestination destination, RemoteCallLifetime call) where TResult : class;
   TResult Post<TResult>(IRemotableTypermediaTommand<TResult> command, RequestDestination destination, RemoteCallLifetime call) where TResult : class;
   void Post(IRemotableTypermediaTommand command, RequestDestination destination, RemoteCallLifetime call);
}
