namespace Compze.Tessaging.Typermedia;

///<summary>The endpoint rejected the call because it was stopping. It certainly wasn't executed, so the caller can make it again to the<br/>
/// endpoint's successor, its next process.</summary>
///<remarks>A call from an endpoint to another, or from a <see cref="Client.TypermediaClient"/>, waits for the next process by itself, within the caller's<br/>
/// handler-availability timeout. It gets this only when the calling endpoint is stopping too, or the client is being disposed. So does a call to a type<br/>
/// that the calling endpoint serves itself.</remarks>
public sealed class EndpointStoppingBeforeExecutionException : TessageNotExecutedException
{
   internal EndpointStoppingBeforeExecutionException(string details, Exception? cause = null) : base(details, cause) {}
}
