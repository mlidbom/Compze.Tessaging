namespace Compze.Tessaging.Endpoints.Discovery;

///<summary>Publishes the addresses that endpoints listen at, so that other processes can discover the endpoints<br/>
/// through an <see cref="IEndpointRegistry"/>. Declare which announcers an endpoint uses with<br/>
/// <see cref="EndpointBuilder.AnnounceAddressTo"/> or <see cref="EndpointBuilder.ParticipateIn{TRegistry}"/>.</summary>
public interface IEndpointAddressAnnouncer
{
   ///<summary>Announces that the endpoint listens at <paramref name="address"/>. Replaces the address announced<br/>
   /// for the endpoint before.</summary>
   void AnnounceEndpointAddress(EndpointId endpointId, EndpointAddress address);

   ///<summary>Retracts <paramref name="address"/>, because the endpoint stops listening at it. Does nothing if<br/>
   /// another address has been announced for the endpoint since, such as by a newer instance of it.</summary>
   void RetractEndpointAddress(EndpointId endpointId, EndpointAddress address);
}
