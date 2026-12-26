using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.Hosting.Testing;

///<summary>A tessage that an endpoint has marked failed. Returned by<br/>
/// <see cref="TestingEndpointHost.AwaitHandlingFailureAsync{TTessage}"/>.</summary>
public sealed class EndpointHandlingFailure
{
   internal EndpointHandlingFailure(EndpointId endpoint, Exception exception)
   {
      Endpoint = endpoint;
      Exception = exception;
   }

   ///<summary>The endpoint that marked the tessage failed.</summary>
   public EndpointId Endpoint { get; }

   ///<summary>The exception that the last handling attempt failed with.</summary>
   public Exception Exception { get; }
}
