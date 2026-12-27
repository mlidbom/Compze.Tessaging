namespace Compze.Tessaging.Typermedia;

///<summary>The endpoint rejected a call because it was stopping. The call was not executed.</summary>
///<remarks>A call to another endpoint does not throw it, but waits for that endpoint's next process. If none comes<br/>
/// in time, it can be the inner exception of the <see cref="HandlerUnavailableException"/>. A call throws it only<br/>
/// if the calling endpoint handles the type itself, and is stopping.</remarks>
public sealed class EndpointStoppingBeforeExecutionException : TessageNotExecutedException
{
   internal EndpointStoppingBeforeExecutionException(string details, Exception? cause = null) : base(details, cause) {}
}
