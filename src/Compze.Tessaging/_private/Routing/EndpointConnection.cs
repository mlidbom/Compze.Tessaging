using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

///<summary>One process of another endpoint, which a <see cref="TypermediaRouter{TConnection}"/> has discovered and routes tueries and typermedia<br/>
/// tommands to. The endpoint's next process gets a connection of its own, also when it listens at the same address.</summary>
class EndpointConnection
{
   ///<summary>What the process answered when discovery asked it who it is.</summary>
   public EndpointInformation EndpointInformation { get; }

   ///<summary>Where the process listens. The identity of its endpoint is the id of <see cref="EndpointInformation"/>.</summary>
   internal EndpointAddress RemoteAddress { get; }

   internal EndpointConnection(EndpointAddress remoteAddress, EndpointInformation endpointInformation)
   {
      RemoteAddress = remoteAddress;
      EndpointInformation = endpointInformation;
   }

   ///<summary>Whether the router sends tueries and typermedia tommands over this connection. The router reads and changes it while holding its monitor.</summary>
   internal bool IsOpenForCalls => !_isClosedForCalls && _suspendedAfterQuestion == null;
   bool _isClosedForCalls;
   ///<summary>The number of the last question that discovery had asked when a call couldn't reach the process. Null while calls aren't suspended.</summary>
   long? _suspendedAfterQuestion;

   ///<summary>For good: the process has rejected a call because it is stopping.</summary>
   ///<param name="rejection">What that call failed with.</param>
   internal void CloseForCalls(PeerExchangeFailedException rejection)
   {
      _isClosedForCalls = true;
      _rejection = rejection.Cause;
   }
   Exception? _rejection;

   ///<summary>Why the process gets no calls. Null while the connection is open for them.</summary>
   internal Exception? ReasonForNoCalls => _rejection ?? CallFailure;

   ///<summary>Suspends calls until <see cref="ResumeCalls"/>: one couldn't reach the process.</summary>
   ///<param name="lastQuestion">The number of the last question that discovery has asked.</param>
   ///<param name="failure">What that call failed with.</param>
   internal void SuspendCalls(long lastQuestion, PeerExchangeFailedException failure)
   {
      _suspendedAfterQuestion = lastQuestion;
      CallFailure = failure.Cause;
   }

   ///<summary>Why a call couldn't reach the process, while calls are suspended for that. Otherwise null.</summary>
   internal Exception? CallFailure { get; private set; }

   ///<summary>Has calls go over the connection again, now that the process has answered question <paramref name="answeredQuestion"/>. An answer to a<br/>
   /// question that was asked before the calls were suspended says nothing of whether the process can be reached since, and changes nothing.</summary>
   internal void ResumeCalls(long answeredQuestion)
   {
      if(!(answeredQuestion > _suspendedAfterQuestion)) return;
      _suspendedAfterQuestion = null;
      CallFailure = null;
   }

   ///<summary>Whether the process couldn't be reached at <see cref="RemoteAddress"/> when something was last sent there. If it answers at another registered address, it's then<br/>
   /// connected there instead.</summary>
   internal virtual bool CouldNotReachProcess => _suspendedAfterQuestion != null;

   ///<summary>Whether discovery is to ask again who listens at <see cref="RemoteAddress"/>: while the connection isn't open for calls, the endpoint's<br/>
   /// next process can listen there, or this one may be reachable again.</summary>
   internal virtual bool RequiresRediscovery() => !IsOpenForCalls;
}
