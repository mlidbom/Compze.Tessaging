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

   internal bool IsOpenForCalls => !_isClosedForCalls && _suspendedAfterQueryNumber == null;
   bool _isClosedForCalls;
   long? _suspendedAfterQueryNumber;

   internal void CloseForCalls(PeerExchangeFailedException rejection)
   {
      _isClosedForCalls = true;
      _rejection = rejection.Cause;
   }
   Exception? _rejection;

   internal Exception? CallBlockingFailure => _rejection ?? CallFailure;

   internal void SuspendCalls(long lastQueryNumber, PeerExchangeFailedException failure)
   {
      _suspendedAfterQueryNumber = lastQueryNumber;
      CallFailure = failure.Cause;
   }

   internal Exception? CallFailure { get; private set; }

   internal void ResumeCalls(long answeredQueryNumber)
   {
      if(!(answeredQueryNumber > _suspendedAfterQueryNumber)) return;
      _suspendedAfterQueryNumber = null;
      CallFailure = null;
   }

   internal virtual bool HasFailedToReachProcess => _suspendedAfterQueryNumber != null;

   internal virtual bool RequiresRediscovery() => !IsOpenForCalls;
}
