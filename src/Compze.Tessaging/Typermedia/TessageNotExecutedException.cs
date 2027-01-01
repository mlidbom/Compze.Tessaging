namespace Compze.Tessaging.Typermedia;

///<summary>Thrown when a remotable tuery or typermedia tommand was not executed. The call can safely be made<br/>
/// again.</summary>
///<remarks>
/// <para>The derived exceptions indicate why the endpoint that handles the type could not be reached. If the call's<br/>
/// deadline expired, the inner exception is a <see cref="TimeoutException"/>.</para>
/// <para>The handler of a tuery may have run in part. An endpoint that hands over to its successor cancels the<br/>
/// tueries that are still running one second after its stop began, and their callers send them to the successor<br/>
/// (<see cref="Endpoints.IEndpoint.HandOverToSuccessorAsync"/>). If a caller cannot reach the successor in time,<br/>
/// its tuery throws this exception. A tuery's handler only reads, so the call can still safely be made again.</para>
///</remarks>
public class TessageNotExecutedException : Exception
{
   internal TessageNotExecutedException(string details, Exception? cause = null) : base(details, cause) {}
}
