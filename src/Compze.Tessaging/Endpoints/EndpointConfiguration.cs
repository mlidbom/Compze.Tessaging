namespace Compze.Tessaging.Endpoints;

///<summary>The identity of an endpoint. Registered in the endpoint's container.</summary>
public class EndpointConfiguration(string name, EndpointId id)
{
   internal string Name { get; } = name;
   ///<summary>The id of the endpoint.</summary>
   public EndpointId Id { get; } = id;
}
