using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Administration._private;

class RetryFailedTessageTommand : Remotable.AtMostOnce.EndpointAddressedTypermediaTommand, IAdministrationTommand, IAdministrationTessage
{
   readonly TessageId _failedTessage;

   internal RetryFailedTessageTommand(EndpointId administeredEndpoint, TessageId failedTessage) : base(administeredEndpoint) => _failedTessage = failedTessage;

   async Task IAdministrationTommand.ExecuteAsync(EndpointUnderAdministration endpoint, CancellationToken cancellationToken) =>
      await endpoint.Inbox.RetryAsync(_failedTessage, cancellationToken).caf();
}
