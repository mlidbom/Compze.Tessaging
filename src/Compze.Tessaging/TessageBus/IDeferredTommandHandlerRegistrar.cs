using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus;

///<summary>Registers deferred tommand handlers. A deferred handler runs in its own unit of work after the sender's<br/>
/// has committed, also when the endpoint sent the tommand itself.</summary>
///<remarks>
/// <para>Use deferred handlers for work of several steps that must each be durable: the handler of each step sends<br/>
/// the tommand of the next step.</para>
/// <para>Once the sender has committed, the tommand will be handled, even if the process crashes or restarts. The<br/>
/// endpoint retries a handler that fails, as its <see cref="RetryPolicy"/> allows. The sender does not wait for<br/>
/// the handler, or see it fail. Tommands that the endpoint sends itself are handled exactly once, by default in<br/>
/// the order their senders committed (<see cref="HandlingOrder"/>).</para>
/// <para>The endpoint cannot send itself such a tommand before it starts, or after its stop has ended: the send<br/>
/// throws. A tommand sent while it stops is handled after its next start.</para>
///</remarks>
public interface IDeferredTommandHandlerRegistrar
{
   //todo: Tevent handlers can't be deferred. A design for it was postponed until a consumer needs it: when the endpoint itself publishes an
   //   exactly-once tevent, it would admit the tevent to its own inbox in the publisher's transaction. The inbox would then run only the
   //   deferred handlers, since the others have run in the publisher's unit of work. A tevent from another endpoint would still run all its
   //   handlers in the inbox's unit of work.

   ///<summary>Registers the deferred handler of <typeparamref name="TTommand"/>. A tommand type can have only one<br/>
   /// handler, deferred or not.</summary>
   ///<param name="handler">Gets the tommand, a resolver for the components it needs, and a token that is cancelled<br/>
   /// when the endpoint's stop is forced (<see cref="Endpoints.IEndpoint.StopAsync"/>). A tommand whose handling<br/>
   /// is interrupted by that is handled again after the endpoint's next start.</param>
   ///<param name="order">Whether the tommands are handled one at a time, in the order the endpoint received them.<br/>
   /// Use <see cref="HandlingOrder.Unordered"/> for work that does not have to wait for other tommands.</param>
   ///<param name="transactionTimeout">How long the transaction that handles a tommand may take. If it takes<br/>
   /// longer, it rolls back, and counts as a failed handling attempt. Null means 45 seconds. It cannot be longer<br/>
   /// than <see cref="System.Transactions.TransactionManager.MaximumTimeout"/>, which is 10 minutes by default.<br/>
   /// The transaction holds a database connection and its locks for as long as the handler runs.</param>
   IDeferredTommandHandlerRegistrar ForTommand<TTommand>(Func<TTommand, IUnitOfWorkResolver, CancellationToken, Task> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTommand : IExactlyOnceTommand;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   ///<inheritdoc cref="ForTommand{TTommand}(Func{TTommand,IUnitOfWorkResolver,CancellationToken,Task},HandlingOrder,Nullable{TimeSpan})"/>
   IDeferredTommandHandlerRegistrar ForTommand<TTommand>(Func<TTommand, IUnitOfWorkResolver, Task> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTommand : IExactlyOnceTommand
      => ForTommand<TTommand>((tommand, unitOfWork, _) => handler(tommand, unitOfWork), order, transactionTimeout);

   internal IDeferredTommandHandlerRegistrar Register<TTommand>(TessageHandler<TTommand, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTommand : IExactlyOnceTommand;
}
