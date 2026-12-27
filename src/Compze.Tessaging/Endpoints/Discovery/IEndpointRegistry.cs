using Compze.Tessaging.Endpoints.Discovery._private;

namespace Compze.Tessaging.Endpoints.Discovery;

///<summary>Lists the addresses of running endpoints. Endpoints and<br/>
/// <see cref="Typermedia.Client.TypermediaClient"/>s discover other endpoints through it.</summary>
///<remarks>They read it again and again while they run, connect to the addresses it lists, and drop connections to<br/>
/// addresses it no longer lists.</remarks>
public interface IEndpointRegistry
{
    ///<summary>Creates a registry that always lists <paramref name="addresses"/>, for endpoints whose addresses<br/>
    /// are known in advance, such as a server on another machine. An endpoint that starts later at one of the<br/>
    /// addresses is discovered too.</summary>
    ///<param name="addresses">At least one address.</param>
    static IEndpointRegistry FromAddresses(params EndpointAddress[] addresses) => new FixedEndpointRegistry(addresses);

    ///<summary>The addresses that endpoints listen at now, as far as the registry knows.</summary>
    IEnumerable<EndpointAddress> ServerEndpointAddresses { get; }

    ///<summary>Blocks until the listed addresses may have changed, <paramref name="timeout"/> has passed, or<br/>
    /// <paramref name="cancellationToken"/> is cancelled.</summary>
    ///<remarks>The caller reads <see cref="ServerEndpointAddresses"/> each time this method returns. An<br/>
    /// implementation that notices changes should return as soon as one happens, so that endpoints discover each<br/>
    /// other quickly. The default implementation waits for <paramref name="cancellationToken"/> or the whole<br/>
    /// <paramref name="timeout"/>.</remarks>
    ///<param name="timeout">The longest time to wait.</param>
    ///<param name="cancellationToken">Cancelled often, not only when the caller stops. An implementation must then<br/>
    /// return soon, or throw an <see cref="OperationCanceledException"/>.</param>
    void AwaitPossibleMembershipChange(TimeSpan timeout, CancellationToken cancellationToken) => cancellationToken.WaitHandle.WaitOne(timeout);
}
