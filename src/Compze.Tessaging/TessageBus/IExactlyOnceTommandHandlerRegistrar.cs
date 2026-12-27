using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus;

///<summary>Registers handlers of <see cref="IExactlyOnceTommand"/>s.</summary>
public interface IExactlyOnceTommandHandlerRegistrar
{
   ///<summary>Registers the handler of <typeparamref name="TTommand"/>. The handler runs in a unit of work. A<br/>
   /// tommand type can have only one handler.</summary>
   ///<remarks>
   /// <para>A tommand that this endpoint sends is handled in the sender's unit of work, before the send returns.<br/>
   /// The handler's token is the one passed to <see cref="IUnitOfWorkTommandSender.SendAsync"/>. Use<br/>
   /// <see cref="IDeferredTommandHandlerRegistrar"/> for a handler that must run after the sender's unit of work<br/>
   /// has committed.</para>
   /// <para>A tommand from another endpoint is handled in a unit of work of its own. If the handler throws, that<br/>
   /// unit of work rolls back, and the endpoint retries the tommand as its<br/>
   /// <see cref="Endpoints.ExactlyOnce.RetryPolicy"/> allows. The handler's token is cancelled when the endpoint's<br/>
   /// stop is forced (<see cref="Endpoints.IEndpoint.StopAsync"/>). A tommand whose handling is interrupted by<br/>
   /// that is handled again after the endpoint's next start.</para>
   ///</remarks>
   ///<param name="handler">Gets the tommand, and a resolver for the components it needs.</param>
   ///<param name="order">Whether the tommands are handled in the order the endpoint received them. Applies only to<br/>
   /// tommands from other endpoints.</param>
   ///<param name="transactionTimeout">How long the transaction that handles a tommand may take. If it takes<br/>
   /// longer, it rolls back, and counts as a failed handling attempt. Null means 45 seconds. It cannot be longer<br/>
   /// than <see cref="System.Transactions.TransactionManager.MaximumTimeout"/>, which is 10 minutes by default.<br/>
   /// Applies only to tommands from other endpoints.</param>
   IExactlyOnceTommandHandlerRegistrar ForTommand<TTommand>(Func<TTommand, IUnitOfWorkResolver, CancellationToken, Task> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTommand : IExactlyOnceTommand;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   ///<inheritdoc cref="ForTommand{TTommand}(Func{TTommand,IUnitOfWorkResolver,CancellationToken,Task},HandlingOrder,Nullable{TimeSpan})"/>
   IExactlyOnceTommandHandlerRegistrar ForTommand<TTommand>(Func<TTommand, IUnitOfWorkResolver, Task> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTommand : IExactlyOnceTommand
      => ForTommand<TTommand>((tommand, unitOfWork, _) => handler(tommand, unitOfWork), order, transactionTimeout);

   ///<summary>Registers a synchronous handler. When this endpoint sends the tommand itself,<br/>
   /// <see cref="IUnitOfWorkTommandSender.Send"/> can run only a synchronous handler: it throws if the handler is<br/>
   /// asynchronous.</summary>
   ///<inheritdoc cref="ForTommand{TTommand}(Func{TTommand,IUnitOfWorkResolver,CancellationToken,Task},HandlingOrder,Nullable{TimeSpan})"/>
   IExactlyOnceTommandHandlerRegistrar ForTommand<TTommand>(Action<TTommand, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTommand : IExactlyOnceTommand;

   internal IExactlyOnceTommandHandlerRegistrar Register<TTommand>(TessageHandler<TTommand, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTommand : IExactlyOnceTommand;
}
