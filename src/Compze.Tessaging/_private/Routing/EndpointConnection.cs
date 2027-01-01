using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

class EndpointConnection
{
   public EndpointInformation EndpointInformation { get; }

   internal EndpointAddress RemoteAddress => Destination.Address;

   ///<summary>The destination of every request that is meant for the connected instance of the endpoint.</summary>
   internal RequestDestination Destination { get; }

   internal EndpointConnection(EndpointAddress remoteAddress, EndpointInformation endpointInformation)
   {
      Destination = RequestDestination.ForInstance(endpointInformation.Instance, remoteAddress);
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

   internal bool RequiresRediscovery() => ConsumeRediscoveryRequest() || !IsOpenForCalls;

   internal void RequestRediscovery() => Interlocked.Exchange(ref _isRediscoveryRequested, true);
   bool ConsumeRediscoveryRequest() => Interlocked.Exchange(ref _isRediscoveryRequested, false);
   bool _isRediscoveryRequested;

   ///<summary>Must be called with each failure of a request to <see cref="Destination"/>, other than a typermedia call.<br/>
   /// <see cref="SuspendCalls"/> does the same for those.</summary>
   internal void OnRequestFailed(PeerExchangeFailedException failure)
   {
      if(failure.IsInstanceMismatch) RequestRediscovery();
   }
}
