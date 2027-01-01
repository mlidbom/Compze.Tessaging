namespace Compze.Tessaging.Typermedia;

///<summary>The remotable typermedia call that is being handled. Resolve it from the handler's scope or unit of<br/>
/// work, or take it as a parameter of the handler.</summary>
///<remarks>
/// <para><see cref="CancellationToken"/> is cancelled at <see cref="Deadline"/>, when the caller cancels or<br/>
/// disconnects, and when the endpoint's stop is forced.</para>
/// <para>For a tuery from another endpoint or a <see cref="Client.TypermediaClient"/>, it is also cancelled when<br/>
/// the endpoint hands over to its successor, and the handler is still running one second after the stop began. The<br/>
/// caller then sends the tuery to the successor, unless the handler returns a result all the same. See<br/>
/// <see cref="Endpoints.IEndpoint.HandOverToSuccessorAsync"/>.</para>
///</remarks>
public interface IRemoteTypermediaCall
{
   ///<summary>The deadline of the call. The handler can pass it to the calls that it makes itself.</summary>
   RemoteCallDeadline Deadline { get; }
   ///<summary>The cancellation token of the call.</summary>
   CancellationToken CancellationToken { get; }
}
