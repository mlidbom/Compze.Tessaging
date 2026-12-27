namespace Compze.Tessaging.Endpoints.Discovery;

///<summary>A registry that endpoints both discover each other through and announce themselves in. See<br/>
/// <see cref="EndpointBuilder.ParticipateIn{TRegistry}"/>.</summary>
public interface IEndpointRegistryAndAnnouncer : IEndpointRegistry, IEndpointAddressAnnouncer;
