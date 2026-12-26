using Compze.Tessaging.Peers._internal;

namespace Compze.Tessaging.Peers;

///<summary>The endpoints that this endpoint knows: those it has discovered, connected or not. In the container of<br/>
/// every endpoint.</summary>
///<remarks>An exactly-once endpoint stores them in its database, and knows them again after a restart. A<br/>
/// best-effort endpoint knows only those that it has discovered since it started.</remarks>
public interface IKnownPeers
{
   ///<summary>The endpoints that this endpoint knows.</summary>
   IReadOnlyList<KnownPeer> Peers { get; }
}
