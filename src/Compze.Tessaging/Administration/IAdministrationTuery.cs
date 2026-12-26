using Compze.Tessaging.Administration._private;

namespace Compze.Tessaging.Administration;

///<summary>A tuery of an endpoint's administration API. Get its result through an<br/>
/// <see cref="IAdministrationNavigator"/>. Only Compze implements it.</summary>
public interface IAdministrationTuery<TResult> where TResult : class
{
   internal Task<TResult> ExecuteAsync(EndpointUnderAdministration endpoint, CancellationToken cancellationToken);
}
