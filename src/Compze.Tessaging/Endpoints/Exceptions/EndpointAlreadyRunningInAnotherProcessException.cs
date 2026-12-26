namespace Compze.Tessaging.Endpoints.Exceptions;

///<summary>Thrown when an exactly-once endpoint is started while another instance of it holds the endpoint, in<br/>
/// another process or in this one. The message names the endpoint, its domain database, and the process that holds<br/>
/// it.</summary>
///<remarks>A process that has crashed does not hold the endpoint any more, so the endpoint can be started again at<br/>
/// once. See <see cref="ExactlyOnce.ExactlyOnceEndpointBuilder.EnableProcessHandover"/> for starting an endpoint<br/>
/// while an earlier process still runs it.</remarks>
public class EndpointAlreadyRunningInAnotherProcessException : Exception
{
   internal EndpointAlreadyRunningInAnotherProcessException(string message) : base(message) {}
}
