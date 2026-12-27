using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus;

///<summary>Registers handlers of tevents that are not exactly-once. Registering a handler of an exactly-once type<br/>
/// throws. Use <see cref="IExactlyOnceTeventHandlerRegistrar"/> for those.</summary>
public interface IBestEffortTeventHandlerRegistrar
{
   ///<summary>Registers a handler of the tevents compatible with <typeparamref name="TTevent"/>. The handler runs<br/>
   /// in a unit of work.</summary>
   ///<remarks>
   /// <para>A tevent that this endpoint publishes is handled in the publisher's unit of work, before the publish<br/>
   /// returns. The handler's token is the one passed to <see cref="IUnitOfWorkTeventPublisher.PublishAsync"/>.</para>
   /// <para>A tevent from another endpoint is handled in a unit of work of its own. If the handler throws, that<br/>
   /// unit of work rolls back, and the tevent is not handled again. The exception is logged, and thrown when the<br/>
   /// endpoint is disposed. The handler's token is cancelled when the endpoint's stop is forced<br/>
   /// (<see cref="Endpoints.IEndpoint.StopAsync"/>).</para>
   /// <para>If <typeparamref name="TTevent"/> is a remotable base type of exactly-once tevents, such as<br/>
   /// <see cref="IRemotableTevent"/>, an exactly-once endpoint handles those from other endpoints too, as<br/>
   /// described for <see cref="IExactlyOnceTeventHandlerRegistrar"/>. A best-effort endpoint rejects them, and<br/>
   /// they stay undelivered in the publisher's outbox.</para>
   /// <para>A handler of a type that is not remotable, such as <see cref="ITevent"/>, does not subscribe the<br/>
   /// endpoint to other endpoints' tevents. It gets the tevents that this endpoint publishes, and those that<br/>
   /// arrive from other endpoints because of another subscription.</para>
   ///</remarks>
   ///<param name="handler">Gets the tevent, and a resolver for the components it needs.</param>
   ///<param name="order">Whether exactly-once tevents from other endpoints are handled in the order the endpoint<br/>
   /// received them. A tevent is unordered only if all the handlers it runs are.</param>
   ///<param name="transactionTimeout">How long the transaction that handles an exactly-once tevent from another<br/>
   /// endpoint may take. Null means 45 seconds. See<br/>
   /// <see cref="IExactlyOnceTeventHandlerRegistrar.ForTevent{TTevent}(Func{TTevent,IUnitOfWorkResolver,CancellationToken,Task},HandlingOrder,Nullable{TimeSpan})"/>.</param>
   IBestEffortTeventHandlerRegistrar ForTevent<TTevent>(Func<TTevent, IUnitOfWorkResolver, CancellationToken, Task> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   ///<inheritdoc cref="ForTevent{TTevent}(Func{TTevent,IUnitOfWorkResolver,CancellationToken,Task},HandlingOrder,Nullable{TimeSpan})"/>
   IBestEffortTeventHandlerRegistrar ForTevent<TTevent>(Func<TTevent, IUnitOfWorkResolver, Task> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent
      => ForTevent<TTevent>((tevent, unitOfWork, _) => handler(tevent, unitOfWork), order, transactionTimeout);

   ///<summary>Registers a synchronous handler. A synchronous publish, with<br/>
   /// <see cref="IUnitOfWorkTeventPublisher.Publish"/> or by a taggregate, can run only synchronous handlers. It<br/>
   /// throws if a handler of the tevent in the publishing endpoint is asynchronous.</summary>
   ///<inheritdoc cref="ForTevent{TTevent}(Func{TTevent,IUnitOfWorkResolver,CancellationToken,Task},HandlingOrder,Nullable{TimeSpan})"/>
   IBestEffortTeventHandlerRegistrar ForTevent<TTevent>(Action<TTevent, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent;

   internal IBestEffortTeventHandlerRegistrar Register<TTevent>(TessageHandler<TTevent, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent;
}
