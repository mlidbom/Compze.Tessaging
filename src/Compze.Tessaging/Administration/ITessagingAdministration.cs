namespace Compze.Tessaging.Administration;

///<summary>Administers an endpoint, such as listing and retrying the tessages that it has marked failed. A<br/>
/// singleton in the container of every endpoint.</summary>
public interface ITessagingAdministration
{
   ///<summary>Navigates the administration API of this endpoint. Begin with the tueries of<br/>
   /// <see cref="EndpointAdministration"/>.</summary>
   IAdministrationNavigator Navigator { get; }
}
