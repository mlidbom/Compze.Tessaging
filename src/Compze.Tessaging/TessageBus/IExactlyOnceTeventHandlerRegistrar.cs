using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus;

///<summary>Registers handlers of exactly-once tevents: of an <see cref="IExactlyOnceTevent"/> type, or of an<br/>
/// <see cref="IPublisherTevent{TTevent}"/> of one. Registering a handler of another type throws. Use<br/>
/// <see cref="IBestEffortTeventHandlerRegistrar"/> for those.</summary>
public interface IExactlyOnceTeventHandlerRegistrar
{
   ///<summary>Registers a handler of the tevents compatible with <typeparamref name="TTevent"/>. The handler runs<br/>
   /// in a unit of work.</summary>
   ///<remarks>
   /// <para>A tevent that this endpoint publishes is handled in the publisher's unit of work, before the publish<br/>
   /// returns. The handler's token is the one passed to <see cref="IUnitOfWorkTeventPublisher.PublishAsync"/>.</para>
   /// <para>A tevent from another endpoint is handled in a unit of work of its own. If the handler throws, that<br/>
   /// unit of work rolls back, and the endpoint retries the tevent as its<br/>
   /// <see cref="Endpoints.ExactlyOnce.RetryPolicy"/> allows. The handler's token is cancelled when the endpoint's<br/>
   /// stop is forced (<see cref="Endpoints.IEndpoint.StopAsync"/>). A tevent whose handling is interrupted by that<br/>
   /// is handled again after the endpoint's next start.</para>
   ///</remarks>
   ///<param name="handler">Gets the tevent, and a resolver for the components it needs.</param>
   ///<param name="order">Whether the tevents are handled in the order the endpoint received them. A tevent is<br/>
   /// unordered only if all the handlers it runs are. Applies only to tevents from other endpoints.</param>
   ///<param name="transactionTimeout">How long the transaction that handles a tevent may take. If it takes longer,<br/>
   /// it rolls back, and counts as a failed handling attempt. Null means 45 seconds. It cannot be longer than<br/>
   /// <see cref="System.Transactions.TransactionManager.MaximumTimeout"/>, which is 10 minutes by default. If the<br/>
   /// handlers of a tevent have different timeouts, the longest applies. Applies only to tevents from other<br/>
   /// endpoints.</param>
   IExactlyOnceTeventHandlerRegistrar ForTevent<TTevent>(Func<TTevent, IUnitOfWorkResolver, CancellationToken, Task> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   ///<inheritdoc cref="ForTevent{TTevent}(Func{TTevent,IUnitOfWorkResolver,CancellationToken,Task},HandlingOrder,Nullable{TimeSpan})"/>
   IExactlyOnceTeventHandlerRegistrar ForTevent<TTevent>(Func<TTevent, IUnitOfWorkResolver, Task> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent
      => ForTevent<TTevent>((tevent, unitOfWork, _) => handler(tevent, unitOfWork), order, transactionTimeout);

   ///<summary>Registers a synchronous handler. A synchronous publish, with<br/>
   /// <see cref="IUnitOfWorkTeventPublisher.Publish"/> or by a taggregate, can run only synchronous handlers. It<br/>
   /// throws if a handler of the tevent in the publishing endpoint is asynchronous.</summary>
   ///<inheritdoc cref="ForTevent{TTevent}(Func{TTevent,IUnitOfWorkResolver,CancellationToken,Task},HandlingOrder,Nullable{TimeSpan})"/>
   IExactlyOnceTeventHandlerRegistrar ForTevent<TTevent>(Action<TTevent, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent;

   internal IExactlyOnceTeventHandlerRegistrar Register<TTevent>(TessageHandler<TTevent, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent;
}
