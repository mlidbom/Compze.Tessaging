namespace Compze.Tessaging.Typermedia;

///<summary>The endpoint rejected the call because it was stopping. It certainly wasn't executed, so the caller can make it again to the<br/>
/// endpoint's successor, its next process.</summary>
///<remarks>A call from an endpoint to another, or from a <see cref="Client.TypermediaClient"/>, waits for the next process by itself, within the caller's<br/>
/// handler-availability timeout. When none comes, it gets a <see cref="HandlerUnavailableException"/>, which can have this as its <see cref="Exception.InnerException"/>. A call gets<br/>
/// this one itself only for a type that the calling endpoint serves itself, when that endpoint is stopping.</remarks>
public sealed class EndpointStoppingBeforeExecutionException : TessageNotExecutedException
{
   internal EndpointStoppingBeforeExecutionException(string details, Exception? cause = null) : base(details, cause) {}
}
