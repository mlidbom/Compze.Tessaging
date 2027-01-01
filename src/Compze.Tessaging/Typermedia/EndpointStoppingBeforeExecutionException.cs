namespace Compze.Tessaging.Typermedia;

///<summary>The endpoint rejected a call because it was stopping. The call was not executed.</summary>
///<remarks>
/// <para>A call to another endpoint does not throw it, but waits for that endpoint's next process. If none comes<br/>
/// in time, it can be the inner exception of the <see cref="HandlerUnavailableException"/>. A call throws it only<br/>
/// if the calling endpoint handles the type itself, and is stopping.</para>
/// <para>It can also mean that the endpoint cancelled a tuery because it handed over to its successor. The tuery's<br/>
/// handler may then have run in part: see <see cref="TessageNotExecutedException"/>.</para>
///</remarks>
public sealed class EndpointStoppingBeforeExecutionException : TessageNotExecutedException
{
   internal EndpointStoppingBeforeExecutionException(string details, Exception? cause = null) : base(details, cause) {}
}
