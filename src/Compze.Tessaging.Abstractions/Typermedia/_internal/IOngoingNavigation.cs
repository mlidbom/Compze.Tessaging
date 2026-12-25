using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia._internal;

interface IOngoingNavigation
{
   TResult Get<TResult>(IRemotableTuery<TResult> tuery) where TResult : class;

   TResult Post<TResult>(IRemotableTypermediaTommand<TResult> tommand) where TResult : class;

   void Post(IRemotableTypermediaTommand tommand);

   Task<TResult> GetAsync<TResult>(IRemotableTuery<TResult> tuery) where TResult : class;

   Task<TResult> PostAsync<TResult>(IRemotableTypermediaTommand<TResult> tommand) where TResult : class;

   Task PostAsync(IRemotableTypermediaTommand tommand);

   void ThrowIfStepCannotStart();
}
