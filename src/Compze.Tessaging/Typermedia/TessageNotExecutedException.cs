namespace Compze.Tessaging.Typermedia;

///<summary>Thrown when a remotable tuery or typermedia tommand was not executed. The call can safely be made<br/>
/// again.</summary>
///<remarks>The derived exceptions indicate why the endpoint that handles the type could not be reached. If the call's<br/>
/// deadline expired, the inner exception is a <see cref="TimeoutException"/>.</remarks>
public class TessageNotExecutedException : Exception
{
   internal TessageNotExecutedException(string details, Exception? cause = null) : base(details, cause) {}
}
