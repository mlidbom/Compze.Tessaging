using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.SqlLayer;

class EndpointTableNumbering(Func<EndpointId, int?> getEndpointNumber)
{
   internal static readonly EndpointTableNumbering NoNumbers = new(_ => null);

   readonly Func<EndpointId, int?> _getEndpointNumber = getEndpointNumber;

   internal EndpointTableSet GetTableSet(EndpointConfiguration endpoint) => GetTableSet(endpoint.Name, endpoint.Id);

   internal EndpointTableSet GetTableSet(string endpointName, EndpointId endpointId) =>
      _getEndpointNumber(endpointId) is {} number ? EndpointTableSet.FromNumber(endpointName, number) : EndpointTableSet.FromName(endpointName);
}
