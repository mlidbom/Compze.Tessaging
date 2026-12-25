using Compze.Internals.Contracts;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Engine._private;

sealed class SynchronousCall
{
   internal static SynchronousCall Execute { get; } = new("Execute", "ExecuteAsync");

   internal static SynchronousCall Publish { get; } = new("Publish", "PublishAsync");

   internal static SynchronousCall Send { get; } = new("Send", "SendAsync");

   internal static SynchronousCall Get { get; } = new("Get", "GetAsync");

   internal static SynchronousCall Post { get; } = new("Post", "PostAsync");

   readonly string _name;
   readonly string _asynchronousForm;

   SynchronousCall(string name, string asynchronousForm)
   {
      _name = name;
      _asynchronousForm = asynchronousForm;
   }

   internal void AssertSynchronousHandler(Type tessageType, bool isSynchronous) =>
      State.Assert(isSynchronous,
                   $"The handler of {tessageType.FullName} was registered in its asynchronous form, and {_name} is synchronous. {GetSynchronousCallGuidance("the handler in its synchronous form")}");

   internal void AssertSynchronousTeventHandlers(IReadOnlyList<TeventHandlerRegistration> handlers, ITevent tevent)
   {
      var asynchronousHandlers = handlers.Where(it => !it.Handler.IsSynchronous).ToList();
      State.Assert(asynchronousHandlers.Count == 0,
                   $"""
                          Publishing {tevent.GetType().FullName} runs participation handlers registered in their asynchronous form, and {_name} is synchronous. The handlers subscribed to: {string.Join(", ", asynchronousHandlers.Select(it => it.SubscribedTeventType.FullName))}. {GetSynchronousCallGuidance("those handlers in their synchronous form")}
                          A taggregate publishes its tevents synchronously, so a participation handler of a taggregate's tevents must be registered in its synchronous form.
                          """);
   }

   string GetSynchronousCallGuidance(string handlerDescription) =>
      $"A synchronous call runs only handlers registered in their synchronous form: waiting for an asynchronous one needs a free thread-pool thread, and stalls while the pool is busy. Call {_asynchronousForm}, or register {handlerDescription}.";
}
