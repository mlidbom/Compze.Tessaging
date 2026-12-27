using Compze.Tessaging.Administration._private;

namespace Compze.Tessaging.Administration;

///<summary>A tommand of an endpoint's administration API. Post it through an<br/>
/// <see cref="IAdministrationNavigator"/>. Only Compze implements it.</summary>
public interface IAdministrationTommand
{
   internal Task ExecuteAsync(EndpointUnderAdministration endpoint, CancellationToken cancellationToken);
}
