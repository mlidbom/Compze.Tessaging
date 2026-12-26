using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia;

///<summary>Registers handlers of <see cref="INonTransactionalTypermediaTommand"/>s. They run in a scope, outside<br/>
/// any transaction. Use them for work outside the database, such as sending an email or running a program.</summary>
///<remarks>
/// <para>A handler runs at most once for each post. If it throws, what it did before that remains. To store<br/>
/// something before it does its work, a handler can execute a strictly local tommand through<br/>
/// <see cref="IIndependentLocalTypermediaNavigator"/>.</para>
/// <para>A handler's token is cancelled at the call's deadline, when the caller cancels or disconnects, and when<br/>
/// the endpoint's stop is forced. At the deadline the caller gets a <see cref="TessageOutcomeUnknownException"/>,<br/>
/// even if the handler continues.</para>
///</remarks>
public interface INonTransactionalTypermediaTommandHandlerRegistrar
{
   ///<summary>Registers the handler of <typeparamref name="TTommand"/>, a tommand without a result. A tommand type<br/>
   /// can have only one handler.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar ForTommand<TTommand>(Func<TTommand, IScopeResolver, CancellationToken, Task> handler) where TTommand : INonTransactionalTypermediaTommand;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar ForTommand<TTommand>(Func<TTommand, IScopeResolver, Task> handler) where TTommand : INonTransactionalTypermediaTommand
      => ForTommand<TTommand>((tommand, scope, _) => handler(tommand, scope));

   ///<summary>Registers a synchronous handler. When the calling endpoint handles the tommand itself,<br/>
   /// <see cref="IRemotableTypermediaNavigator.Post(IRemotableTypermediaTommand,CancellationToken,RemoteCallDeadline?)"/><br/>
   /// can run only a synchronous handler.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar ForTommand<TTommand>(Action<TTommand, IScopeResolver, CancellationToken> handler) where TTommand : INonTransactionalTypermediaTommand;

   ///<summary>Registers a synchronous handler that does not need the cancellation token.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar ForTommand<TTommand>(Action<TTommand, IScopeResolver> handler) where TTommand : INonTransactionalTypermediaTommand
      => ForTommand<TTommand>((tommand, scope, _) => handler(tommand, scope));

   ///<summary>Registers the handler of <typeparamref name="TTommand"/>, a tommand with a result. A tommand type<br/>
   /// can have only one handler.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar ForTommand<TTommand, TResult>(Func<TTommand, IScopeResolver, CancellationToken, Task<TResult>> handler) where TTommand : INonTransactionalTypermediaTommand<TResult> where TResult : class;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar ForTommand<TTommand, TResult>(Func<TTommand, IScopeResolver, Task<TResult>> handler) where TTommand : INonTransactionalTypermediaTommand<TResult> where TResult : class
      => ForTommand<TTommand, TResult>((tommand, scope, _) => handler(tommand, scope));

   ///<summary>Registers a synchronous handler. When the calling endpoint handles the tommand itself, a synchronous<br/>
   /// post can run only a synchronous handler.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar ForTommand<TTommand, TResult>(Func<TTommand, IScopeResolver, CancellationToken, TResult> handler) where TTommand : INonTransactionalTypermediaTommand<TResult> where TResult : class;

   ///<summary>Registers a synchronous handler that does not need the cancellation token.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar ForTommand<TTommand, TResult>(Func<TTommand, IScopeResolver, TResult> handler) where TTommand : INonTransactionalTypermediaTommand<TResult> where TResult : class
      => ForTommand<TTommand, TResult>((tommand, scope, _) => handler(tommand, scope));

   internal INonTransactionalTypermediaTommandHandlerRegistrar Register<TTommand>(TessageHandler<TTommand, IScopeResolver> handler) where TTommand : INonTransactionalTypermediaTommand;

   internal INonTransactionalTypermediaTommandHandlerRegistrar Register<TTommand, TResult>(TessageHandlerWithResult<TTommand, IScopeResolver, TResult> handler) where TTommand : INonTransactionalTypermediaTommand<TResult> where TResult : class;
}
