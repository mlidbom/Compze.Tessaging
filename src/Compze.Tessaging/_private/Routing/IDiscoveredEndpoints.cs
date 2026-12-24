using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

///<summary>The connections to the endpoints that an <see cref="EndpointDiscovery"/> finds. Discovery alone calls the members, one at a time, and<br/>
/// awaits each before it calls the next.</summary>
interface IDiscoveredEndpoints
{
   ///<summary>Selects those of <paramref name="candidates"/>, which are registered addresses, where discovery is to ask who listens: every address<br/>
   /// without a connection, those whose connection requires it (<see cref="EndpointConnection.RequiresRediscovery"/>), and those of<br/>
   /// <paramref name="failedAddresses"/>, where the last question failed. None once nothing is connected to any more.</summary>
   IReadOnlyList<EndpointAddress> SelectAddressesToAsk(IReadOnlyList<EndpointAddress> candidates, IReadOnlySet<EndpointAddress> failedAddresses);

   ///<summary>Drops every connection to an address that isn't one of <paramref name="registeredAddresses"/>: the process there has stopped, or crashed.</summary>
   Task DropUnregisteredAsync(IReadOnlySet<EndpointAddress> registeredAddresses);

   ///<summary>Connects to the endpoint that <paramref name="answer"/> tells of, in place of any connection to an earlier process of it. A process that is already<br/>
   /// connected stays connected where it is, if it can be reached there.</summary>
   Task ConnectAsync(EndpointDiscovery.Answer answer, CancellationToken cancellationToken);
}
