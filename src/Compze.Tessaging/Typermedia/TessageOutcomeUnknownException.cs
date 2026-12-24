using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging.Typermedia;

///<summary>The receiver could have executed the request. Repeating a post could repeat committed work.</summary>
///<remarks>An endpoint that stops normally doesn't cause it, whenever the request is sent. What does: its process crashes or is killed, its stop is forced,<br/>
/// such as when a handler still runs after 30 seconds, or the connection is lost.</remarks>
///<remarks>When a tuery's connection is lost, the endpoint or <see cref="TypermediaClient"/> that sent it has already tried to ask it once more before it throws this,<br/>
/// unless that endpoint is stopping, or the client is being disposed. If no process of the receiving endpoint could be reached in time, the<br/>
/// <see cref="Exception.InnerException"/> is the <see cref="HandlerUnavailableException"/> that says so. A tommand is never sent<br/>
/// again.</remarks>
public sealed class TessageOutcomeUnknownException : Exception
{
   internal TessageOutcomeUnknownException(string details, Exception? cause = null) : base(details, cause) {}
}
