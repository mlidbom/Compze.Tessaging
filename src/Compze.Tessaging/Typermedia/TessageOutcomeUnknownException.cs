using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging.Typermedia;

///<summary>Thrown when a remotable tuery or typermedia tommand may have been executed, but the caller does not<br/>
/// know. Posting a tommand again may repeat its work.</summary>
///<remarks>
/// <para>It is caused by a lost connection, a crash or a forced stop of the receiving endpoint, a failure to<br/>
/// commit the handler's unit of work, or the call's deadline, in which case the inner exception is a<br/>
/// <see cref="TimeoutException"/>. An endpoint that stops without being forced does not cause it.</para>
/// <para>A tuery whose connection is lost is first sent once more, unless the calling endpoint is stopping or the<br/>
/// calling <see cref="TypermediaClient"/> is being disposed. If that fails, the inner exception says why. A<br/>
/// tommand is never sent again.</para>
///</remarks>
public sealed class TessageOutcomeUnknownException : Exception
{
   internal TessageOutcomeUnknownException(string details, Exception? cause = null) : base(details, cause) {}
}
