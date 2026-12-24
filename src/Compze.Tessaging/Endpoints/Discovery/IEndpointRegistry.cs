using Compze.Tessaging.Endpoints.Discovery._private;

namespace Compze.Tessaging.Endpoints.Discovery;

///<summary>
/// Knows the addresses of the server endpoints a sending endpoint should connect to — the read side of endpoint
/// discovery, whose write side is <see cref="IEndpointAddressAnnouncer"/>. An endpoint declares the registry it
/// discovers through in its composition (<c>DiscoverEndpointsThrough(...)</c>; or <c>ParticipateIn(...)</c> for
/// an <see cref="IEndpointRegistryAndAnnouncer"/>): a same-machine
/// suite participates in the shared interprocess registry, and the testing host runs every test's endpoints on
/// one of its own. Declaring none means the endpoint only serves — nothing is discovered, so its
/// router connects to no other endpoint. A <see cref="Typermedia.Client.TypermediaClient"/> gets the registry that it finds
/// endpoints through as it is built.
///
/// The router of the endpoint or client reconciles its connections against the declared registry's live membership, waiting between
/// reconciliation passes in <see cref="AwaitPossibleMembershipChange"/>.
///</summary>
public interface IEndpointRegistry
{
    ///<summary>A registry that always lists <paramref name="addresses"/>: for endpoints at addresses that the application knows, such as a server on another<br/>
    /// machine, when they announce themselves in no registry that it can read.</summary>
    ///<remarks>An endpoint that isn't running yet at its address, or whose process is replaced by another at the same address, is found as soon as it can be connected to.</remarks>
    static IEndpointRegistry FromAddresses(params EndpointAddress[] addresses) => new FixedEndpointRegistry(addresses);

    ///<summary>The addresses that endpoints listen at now, as far as the registry knows.</summary>
    IEnumerable<EndpointAddress> ServerEndpointAddresses { get; }

    ///<summary>Blocks until the registry's membership may have changed, <paramref name="timeout"/> elapses, or<br/>
    /// <paramref name="cancellationToken"/> is cancelled — whichever comes first. A router waits here between reconciliation<br/>
    /// passes: a registry that can observe its own changes (the interprocess registry — every announcement and retraction<br/>
    /// raises a cross-process signal) wakes its waiters at signal latency, so topology changes propagate nearly instantly<br/>
    /// instead of at the waiting interval. The default implementation just waits out the timeout — exactly right for a<br/>
    /// registry whose membership never changes on its own initiative (a fixed address list) or that cannot signal.<br/>
    /// The timeout is not merely a fallback: no signal can announce a crashed process (it signals nothing — its addresses<br/>
    /// just stop being listed), and a failed connection needs a retry that no membership change will trigger, so the<br/>
    /// periodic pass the timeout drives must exist regardless.</summary>
    ///<remarks><paramref name="cancellationToken"/> is cancelled again and again while the endpoint or client runs, not only as it stops: each time that a process has answered<br/>
    /// which endpoint it is. Each call has a token of its own. Return soon once it's cancelled. To throw an <see cref="OperationCanceledException"/> then is the same<br/>
    /// as to return.</remarks>
    void AwaitPossibleMembershipChange(TimeSpan timeout, CancellationToken cancellationToken) => cancellationToken.WaitHandle.WaitOne(timeout);
}
