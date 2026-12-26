using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Typermedia;

///<summary>Registers handlers of tommands that run in a unit of work: <see cref="IAtMostOnceTypermediaTommand"/>s<br/>
/// and strictly local tommands. Registering a handler of another kind of tommand throws. Use<br/>
/// <see cref="INonTransactionalTypermediaTommandHandlerRegistrar"/> for<br/>
/// <see cref="INonTransactionalTypermediaTommand"/>s, and<br/>
/// <see cref="TessageBus.IExactlyOnceTommandHandlerRegistrar"/> for exactly-once tommands.</summary>
///<remarks>For a strictly local tommand, a handler's token is the one that the caller passed to the navigator. For<br/>
/// a remotable tommand, it is cancelled at the call's deadline, when the caller cancels or disconnects, and when<br/>
/// the endpoint's stop is forced.</remarks>
public interface ITypermediaTommandHandlerRegistrar
{
   ///<summary>Registers the handler of <typeparamref name="TTommand"/>, a tommand without a result. The handler<br/>
   /// runs in a unit of work. A tommand type can have only one handler.</summary>
   ITypermediaTommandHandlerRegistrar ForTommand<TTommand>(Func<TTommand, IUnitOfWorkResolver, CancellationToken, Task> handler) where TTommand : ITommand;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   ITypermediaTommandHandlerRegistrar ForTommand<TTommand>(Func<TTommand, IUnitOfWorkResolver, Task> handler) where TTommand : ITommand
      => ForTommand<TTommand>((tommand, unitOfWork, _) => handler(tommand, unitOfWork));

   ///<summary>Registers a synchronous handler. Synchronous calls in the same process, such as<br/>
   /// <see cref="ILocalTypermediaNavigatorSession.Execute(IStrictlyLocalTommand,CancellationToken)"/>, can run<br/>
   /// only synchronous handlers.</summary>
   ITypermediaTommandHandlerRegistrar ForTommand<TTommand>(Action<TTommand, IUnitOfWorkResolver> handler) where TTommand : ITommand;

   ///<summary>Registers the handler of <typeparamref name="TTommand"/>, a tommand with a result. The handler runs<br/>
   /// in a unit of work. A tommand type can have only one handler.</summary>
   ITypermediaTommandHandlerRegistrar ForTommand<TTommand, TResult>(Func<TTommand, IUnitOfWorkResolver, CancellationToken, Task<TResult>> handler) where TTommand : ITommand<TResult> where TResult : class;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   ITypermediaTommandHandlerRegistrar ForTommand<TTommand, TResult>(Func<TTommand, IUnitOfWorkResolver, Task<TResult>> handler) where TTommand : ITommand<TResult> where TResult : class
      => ForTommand<TTommand, TResult>((tommand, unitOfWork, _) => handler(tommand, unitOfWork));

   ///<summary>Registers a synchronous handler. Synchronous calls in the same process can run only synchronous<br/>
   /// handlers.</summary>
   ITypermediaTommandHandlerRegistrar ForTommand<TTommand, TResult>(Func<TTommand, IUnitOfWorkResolver, TResult> handler) where TTommand : ITommand<TResult> where TResult : class;

   internal ITypermediaTommandHandlerRegistrar Register<TTommand>(TessageHandler<TTommand, IUnitOfWorkResolver> handler) where TTommand : ITommand;

   internal ITypermediaTommandHandlerRegistrar Register<TTommand, TResult>(TessageHandlerWithResult<TTommand, IUnitOfWorkResolver, TResult> handler) where TTommand : ITommand<TResult> where TResult : class;
}
