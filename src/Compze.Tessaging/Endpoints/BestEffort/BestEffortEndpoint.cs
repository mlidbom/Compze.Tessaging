using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging.Endpoints.BestEffort;

///<summary>An endpoint without a database. The tevents it sends to other endpoints are delivered best-effort: they<br/>
/// are held in memory while the receiver is disconnected, and can be lost. Declare one by inheriting<br/>
/// <see cref="BestEffortEndpointDeclaration{TIdentity}"/>.</summary>
///<remarks>
/// <para>It serves tueries and typermedia tommands as an <see cref="ExactlyOnce.ExactlyOnceEndpoint"/> does.</para>
/// <para>It does not support exactly-once tessages. Publishing an exactly-once tevent throws, and so does building<br/>
/// an endpoint that registers a handler of an exactly-once tommand, or a handler or observer of an exactly-once<br/>
/// tevent type. If the endpoint subscribes to a remotable base type of exactly-once tevents, such as<br/>
/// <see cref="TessageTypes.IRemotableTevent"/>, it rejects those that other endpoints publish, and they stay<br/>
/// undelivered in the publisher's outbox.</para>
///</remarks>
public class BestEffortEndpoint : Endpoint
{
   internal BestEffortEndpoint(IDependencyInjectionContainer container,
                               EndpointConfiguration configuration,
                               IReadOnlyList<IEndpointAddressAnnouncer> addressAnnouncers,
                               IEndpointRegistry? endpointRegistry)
      : base(container, configuration, addressAnnouncers, endpointRegistry) {}
}
