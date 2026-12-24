namespace Compze.Tessaging.Typermedia;

///<summary>The receiver rejected the request before execution or the caller established that it never sent it. Repeating this attempt cannot duplicate its handler's work.</summary>
///<remarks>When a process that speaks another version of Compze's transport protocol than this one has replaced the receiver's at the same address, the<br/>
/// <see cref="Exception.InnerException"/> is a <see cref="ProtocolVersionMismatchException"/>, which says how a process that launches the<br/>
/// receiver recovers. At another address, only the message of the <see cref="HandlerUnavailableException"/> names it: nobody can know that the process there is the receiver's next<br/>
/// one.</remarks>
public class TessageNotExecutedException : Exception
{
   internal TessageNotExecutedException(string details, Exception? cause = null) : base(details, cause) {}
}
