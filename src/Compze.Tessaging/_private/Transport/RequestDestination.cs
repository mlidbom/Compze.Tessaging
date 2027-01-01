using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Transport;

///<summary>Where a request is sent: an address, and the <see cref="EndpointInstance"/> that the request is meant for.<br/>
/// The address alone doesn't identify the receiver, because the operating system can give the TCP port of an<br/>
/// endpoint that no longer listens to another endpoint.</summary>
sealed class RequestDestination
{
   internal EndpointAddress Address { get; }

   readonly EndpointInstance? _instance;

   RequestDestination(EndpointAddress address, EndpointInstance? instance)
   {
      Address = address;
      _instance = instance;
   }

   ///<summary>For a request that only <paramref name="instance"/> may receive.</summary>
   internal static RequestDestination ForInstance(EndpointInstance instance, EndpointAddress address) => new(address, instance);

   ///<summary>For a request that is meant for whichever endpoint listens at <paramref name="address"/>, such as<br/>
   /// discovery's query.</summary>
   internal static RequestDestination ForAnyInstanceAt(EndpointAddress address) => new(address, instance: null);

   ///<summary>The failure of a request that has this destination, if a connection to <see cref="Address"/> has reached<br/>
   /// <paramref name="reached"/>. Null if <paramref name="reached"/> may receive the request.</summary>
   internal PeerExchangeFailedException? FindInstanceMismatch(EndpointInstance reached) =>
      _instance == null || _instance == reached ? null : PeerExchangeFailedException.FromInstanceMismatch(Address, expected: _instance, reached);
}
