using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.Hosting.Testing;

///<summary>Simulates failures of an <see cref="Endpoint"/> in a test.</summary>
public static class EndpointTestingExtensions
{
   extension(Endpoint endpoint)
   {
      ///<summary>Makes the endpoint stop listening, but leaves its address announced. Other endpoints then cannot<br/>
      /// deliver to it until it is started again as a new instance.</summary>
      public Task SimulateDowntimeAsync()
      {
         return endpoint.StopListeningAsync();
      }
   }
}
