using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.TessageBus;

///<summary>Registers handlers that run when best-effort delivery from another endpoint starts, or resumes after<br/>
/// tevents may have been lost.</summary>
public interface IBestEffortSubscriptionNotifications
{
   ///<summary>Registers a handler that runs when <paramref name="publisher"/> begins to deliver best-effort<br/>
   /// tevents to this endpoint, after each restart of the publisher, and when tevents may have been lost. Use it<br/>
   /// to read the publisher's current state.</summary>
   ///<remarks>The first call confirms that the publisher has received this endpoint's subscriptions. When the<br/>
   /// publisher has restarted, the handler runs after this endpoint has handled the last tevent from before the<br/>
   /// restart. So what the handler reads is never overwritten by an older tevent.</remarks>
   ///<param name="publisher">The endpoint that publishes the tevents.</param>
   ///<param name="handler">Runs in its own scope, outside any transaction, one call at a time. If it throws, it is<br/>
   /// called again after a delay, so it must be safe to repeat. Several notifications can lead to a single call.<br/>
   /// Its token is cancelled when the endpoint stops. The stop waits for the handler, but not for work that the<br/>
   /// handler has started and left running. End such work before the endpoint is disposed, if it uses the<br/>
   /// endpoint's container.</param>
   void OnDeliveryStartedOrResumedFrom(EndpointId publisher, Func<IScopeResolver, CancellationToken, Task> handler);
}
