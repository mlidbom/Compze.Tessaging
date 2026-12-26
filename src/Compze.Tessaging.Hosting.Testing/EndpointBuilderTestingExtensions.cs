using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.Hosting.Testing;

///<summary>Configures an endpoint in ways that only tests need.</summary>
public static class EndpointBuilderTestingExtensions
{
   extension(EndpointBuilder @this)
   {
      ///<summary>Limits each queue of administration tevents to <paramref name="capacity"/> tevents. Use it to<br/>
      /// test what happens when tevents are dropped (<see cref="Administration.IAdministrationTeventsDropped"/>).</summary>
      public void LimitAdministrationTeventQueuesTo(int capacity)
      {
         @this.SetAdministrationTeventQueueCapacity(capacity);
      }
   }
}
