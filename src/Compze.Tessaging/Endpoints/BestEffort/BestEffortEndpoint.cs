using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging.Endpoints.BestEffort;

///<summary>An endpoint without a database. The tevents it sends to other endpoints are delivered best-effort: they<br/>
/// are held in memory while the receiver is disconnected, and can be lost. Declare one by inheriting<br/>
/// <see cref="BestEffortEndpointDeclaration{TIdentity}"/>.</summary>
///<remarks>It serves tueries and typermedia tommands as an <see cref="ExactlyOnce.ExactlyOnceEndpoint"/> does. It<br/>
/// cannot publish, handle or observe exactly-once tevents from other endpoints, or handle exactly-once tommands:<br/>
/// building one that registers such a handler or observer throws, and so does publishing such a tevent.</remarks>
public class BestEffortEndpoint : Endpoint
{
   internal BestEffortEndpoint(IDependencyInjectionContainer container,
                               EndpointConfiguration configuration,
                               IReadOnlyList<IEndpointAddressAnnouncer> addressAnnouncers,
                               IEndpointRegistry? endpointRegistry)
      : base(container, configuration, addressAnnouncers, endpointRegistry) {}
}
