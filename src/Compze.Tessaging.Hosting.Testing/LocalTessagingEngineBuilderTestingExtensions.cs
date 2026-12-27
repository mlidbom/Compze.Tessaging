using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Engine;

namespace Compze.Tessaging.Hosting.Testing;

///<summary>Configures an endpoint, or a container with a LocalTessagingEngine, in ways that only tests need.</summary>
public static class LocalTessagingEngineBuilderTestingExtensions
{
   extension(ILocalTessagingEngineBuilder @this)
   {
      ///<summary>Allows handlers and observers whose dependencies are not registered. Without it, building the<br/>
      /// endpoint, or the first use of the engine, throws. Such a handler throws when it runs. Use it in a test<br/>
      /// that registers all handlers of an application, but only the components that the test needs.</summary>
      ///<remarks>Such a test does not notice that the application itself lacks a registration. Test that<br/>
      /// separately, with the application's production configuration.</remarks>
      public void AllowHandlersWithMissingDependencies() =>
         @this.RegisterTessageBusHandlers(handle => handle.AllowMissingDependencies());
   }
}
