using Compze.Tessaging.Administration._private;

namespace Compze.Tessaging.Administration;

///<summary>A tommand of an endpoint's administration API: an act on the endpoint that a resource holds, such as retrying a<br/>
/// tessage its inbox marked failed. Only an <see cref="IAdministrationNavigator"/> takes one, and only Compze implements it.</summary>
public interface IAdministrationTommand
{
   internal Task ExecuteAsync(EndpointUnderAdministration endpoint, CancellationToken cancellationToken);
}
