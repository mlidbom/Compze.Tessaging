namespace Compze.Tessaging.Endpoints;

///<summary>Defines the name and id of an endpoint in a type, so that other code can refer to the endpoint, such as<br/>
/// with <c>AccountsEndpoint.Id</c>.</summary>
///<remarks>Usually the endpoint's declaration implements it. Use a separate type if processes that do not have the<br/>
/// declaration refer to the endpoint. That type needs only this package.</remarks>
public interface IEndpointIdentity
{
   ///<summary>The endpoint's name, for people to read.</summary>
   static abstract string Name { get; }

   ///<summary>The endpoint's id. It must never change.</summary>
   static abstract EndpointId Id { get; }
}
