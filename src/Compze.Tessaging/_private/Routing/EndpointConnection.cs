using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

class EndpointConnection
{
   public EndpointInformation EndpointInformation { get; }

   internal EndpointAddress RemoteAddress { get; }

   internal EndpointConnection(EndpointAddress remoteAddress, EndpointInformation endpointInformation)
   {
      RemoteAddress = remoteAddress;
      EndpointInformation = endpointInformation;
   }

   internal bool IsOpenForCalls => !_isClosedForCalls && _suspendedAfterQuestion == null;
   bool _isClosedForCalls;
   long? _suspendedAfterQuestion;

   internal void CloseForCalls(PeerExchangeFailedException rejection)
   {
      _isClosedForCalls = true;
      _rejection = rejection.Cause;
   }
   Exception? _rejection;

   internal Exception? ReasonForNoCalls => _rejection ?? CallFailure;

   internal void SuspendCalls(long lastQuestion, PeerExchangeFailedException failure)
   {
      _suspendedAfterQuestion = lastQuestion;
      CallFailure = failure.Cause;
   }

   internal Exception? CallFailure { get; private set; }

   internal void ResumeCalls(long answeredQuestion)
   {
      if(!(answeredQuestion > _suspendedAfterQuestion)) return;
      _suspendedAfterQuestion = null;
      CallFailure = null;
   }

   internal virtual bool CouldNotReachProcess => _suspendedAfterQuestion != null;

   internal virtual bool RequiresRediscovery() => !IsOpenForCalls;
}
