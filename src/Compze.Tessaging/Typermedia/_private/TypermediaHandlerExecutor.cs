using Compze.Tessaging._private.Transport;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.TessageTypes;
using Compze.Threading.Tasks;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Typermedia._private;

class TypermediaHandlerExecutor
{
   readonly TessageHandlerMap _handlerMap;
   readonly IScopeFactory _scopeFactory;
   readonly IReadOnlyList<ITessagingSqlLayer.IDomainDatabaseFailures> _domainDatabaseFailures;

   TypermediaHandlerExecutor(TessageHandlerMap handlerMap, IScopeFactory scopeFactory, IEnumerable<ITessagingSqlLayer.IDomainDatabaseFailures> domainDatabaseFailures)
   {
      _handlerMap = handlerMap;
      _scopeFactory = scopeFactory;
      _domainDatabaseFailures = [..domainDatabaseFailures];
   }

   public object ExecuteTuery(ITuery tuery, RemoteCallLifetime call)
   {
      this.Log().Debug($"Executing tuery {tuery.GetType().Name} synchronously");
      var handler = TypermediaRequestRejectedException.GetHandler(tuery.GetType(), _handlerMap.GetRegisteredTueryHandler);
      return _scopeFactory.ExecuteInIsolatedScope(scope =>
      {
         scope.Resolve<RemoteTypermediaCall>().Initialize(call);
         return RunHandler(() => handler.Run(tuery, scope), call.Token);
      });
   }

   public async Task<object> ExecuteTueryAsync(ITuery tuery, RemoteCallLifetime call)
   {
      this.Log().Debug($"Executing tuery {tuery.GetType().Name}");
      var handler = TypermediaRequestRejectedException.GetHandler(tuery.GetType(), _handlerMap.GetRegisteredTueryHandler);
      return await _scopeFactory.ExecuteInIsolatedScopeAsync(scope =>
      {
         scope.Resolve<RemoteTypermediaCall>().Initialize(call);
         return RunHandlerAsync(() => handler.RunAsync(tuery, scope, call.Token), call.Token);
      }).caf();
   }

   public string ExecuteTommandWithResult(IRemotableTypermediaTommand tommand, RemoteCallLifetime call, Func<object, string> prepareResult)
   {
      this.Log().Debug($"Executing tommand with result {tommand.GetType().Name} synchronously");
      if(tommand is INonTransactionalTypermediaTommand)
      {
         var nonTransactionalHandler = TypermediaRequestRejectedException.GetHandler(tommand.GetType(), _handlerMap.GetNonTransactionalTypermediaTommandHandlerWithResult);
         return ExecuteNonTransactionalHandler(scope => nonTransactionalHandler.Run(tommand, scope), prepareResult, call);
      }

      var handler = TypermediaRequestRejectedException.GetHandler(tommand.GetType(), _handlerMap.GetRegisteredTommandHandlerWithResult);
      return ExecuteInNewUnitOfWorkWithDeadlockRetry(unitOfWork => handler.Run(tommand, unitOfWork), prepareResult, call);
   }

   public async Task<string> ExecuteTommandWithResultAsync(IRemotableTypermediaTommand tommand, RemoteCallLifetime call, Func<object, string> prepareResult)
   {
      this.Log().Debug($"Executing tommand with result {tommand.GetType().Name}");
      if(tommand is INonTransactionalTypermediaTommand)
      {
         var nonTransactionalHandler = TypermediaRequestRejectedException.GetHandler(tommand.GetType(), _handlerMap.GetNonTransactionalTypermediaTommandHandlerWithResult);
         return await ExecuteNonTransactionalHandlerAsync(scope => nonTransactionalHandler.RunAsync(tommand, scope, call.Token), prepareResult, call).caf();
      }

      var handler = TypermediaRequestRejectedException.GetHandler(tommand.GetType(), _handlerMap.GetRegisteredTommandHandlerWithResult);
      return await ExecuteInNewUnitOfWorkWithDeadlockRetryAsync(unitOfWork => handler.RunAsync(tommand, unitOfWork, call.Token), prepareResult, call).caf();
   }

   public void ExecuteVoidTommand(IRemotableTypermediaTommand tommand, RemoteCallLifetime call)
   {
      this.Log().Debug($"Executing void tommand {tommand.GetType().Name} synchronously");
      if(tommand is INonTransactionalTypermediaTommand)
      {
         var nonTransactionalHandler = TypermediaRequestRejectedException.GetHandler(tommand.GetType(), _handlerMap.GetNonTransactionalTypermediaVoidTommandHandler);
         ExecuteNonTransactionalHandler<object?>(scope =>
         {
            nonTransactionalHandler.Run(tommand, scope);
            return null;
         }, _ => "", call);
         return;
      }

      var handler = TypermediaRequestRejectedException.GetHandler(tommand.GetType(), _handlerMap.GetRegisteredVoidTommandHandler);
      ExecuteInNewUnitOfWorkWithDeadlockRetry<object?>(unitOfWork =>
      {
         handler.Run(tommand, unitOfWork);
         return null;
      }, _ => "", call);
   }

   public async Task ExecuteVoidTommandAsync(IRemotableTypermediaTommand tommand, RemoteCallLifetime call)
   {
      this.Log().Debug($"Executing void tommand {tommand.GetType().Name}");
      if(tommand is INonTransactionalTypermediaTommand)
      {
         var nonTransactionalHandler = TypermediaRequestRejectedException.GetHandler(tommand.GetType(), _handlerMap.GetNonTransactionalTypermediaVoidTommandHandler);
         await ExecuteNonTransactionalHandlerAsync<object?>(async scope =>
         {
            await nonTransactionalHandler.RunAsync(tommand, scope, call.Token).caf();
            return null;
         }, _ => "", call).caf();
         return;
      }

      var handler = TypermediaRequestRejectedException.GetHandler(tommand.GetType(), _handlerMap.GetRegisteredVoidTommandHandler);
      await ExecuteInNewUnitOfWorkWithDeadlockRetryAsync<object?>(async unitOfWork =>
      {
         await handler.RunAsync(tommand, unitOfWork, call.Token).caf();
         return null;
      }, _ => "", call).caf();
   }

   string ExecuteNonTransactionalHandler<TResult>(Func<IScopeResolver, TResult> handler, Func<TResult, string> prepareResult, RemoteCallLifetime call) =>
      _scopeFactory.ExecuteInIsolatedScope(scope =>
      {
         scope.Resolve<RemoteTypermediaCall>().Initialize(call);
         return prepareResult(RunHandler(() => handler(scope), call.Token));
      });

   async Task<string> ExecuteNonTransactionalHandlerAsync<TResult>(Func<IScopeResolver, Task<TResult>> handler, Func<TResult, string> prepareResult, RemoteCallLifetime call) =>
      await _scopeFactory.ExecuteInIsolatedScopeAsync(async scope =>
      {
         scope.Resolve<RemoteTypermediaCall>().Initialize(call);
         return prepareResult(await RunHandlerAsync(() => handler(scope), call.Token).caf());
      }).caf();

   const int MaxHandlingAttempts = 5;

   string ExecuteInNewUnitOfWorkWithDeadlockRetry<TResult>(Func<IUnitOfWorkResolver, TResult> handler, Func<TResult, string> prepareResult, RemoteCallLifetime call)
   {
      var remainingAttempts = MaxHandlingAttempts;
      while(true)
      {
         try
         {
            return _scopeFactory.ExecuteUnitOfWork(unitOfWork =>
            {
               unitOfWork.Resolve<RemoteTypermediaCall>().Initialize(call);
               var result = RunHandler(() => handler(unitOfWork), call.Token);
               var reply = prepareResult(result);
               call.Token.ThrowIfCancellationRequested();
               return reply;
            });
         }
         catch(TypermediaHandlerFailureException exception) when(CanRetryHandler(exception, call, ref remainingAttempts))
         {
            this.Log().Warning(exception, "The tommand handler's unit of work was a deadlock victim. Retrying the handler.");
         }
      }
   }

   async Task<string> ExecuteInNewUnitOfWorkWithDeadlockRetryAsync<TResult>(Func<IUnitOfWorkResolver, Task<TResult>> handler, Func<TResult, string> prepareResult, RemoteCallLifetime call)
   {
      var remainingAttempts = MaxHandlingAttempts;
      while(true)
      {
         try
         {
            return await _scopeFactory.ExecuteUnitOfWorkAsync(async unitOfWork =>
            {
               unitOfWork.Resolve<RemoteTypermediaCall>().Initialize(call);
               var result = await RunHandlerAsync(() => handler(unitOfWork), call.Token).caf();
               var reply = prepareResult(result);
               call.Token.ThrowIfCancellationRequested();
               return reply;
            }).caf();
         }
         catch(TypermediaHandlerFailureException exception) when(CanRetryHandler(exception, call, ref remainingAttempts))
         {
            this.Log().Warning(exception, "The tommand handler's unit of work was a deadlock victim. Retrying the handler.");
         }
      }
   }

   static bool CanRetryHandler(TypermediaHandlerFailureException exception, RemoteCallLifetime call, ref int remainingAttempts) =>
      !call.Token.IsCancellationRequested && exception.IsRetryable && --remainingAttempts > 0;

#pragma warning disable CA1031 // Carry the actual handler failure across unit-of-work disposal. A commit or rollback failure supersedes it.
   TResult RunHandler<TResult>(Func<TResult> handler, CancellationToken token)
   {
      token.ThrowIfCancellationRequested();
      TResult result;
      try { result = handler(); }
      catch(Exception failure) when(!token.IsCancellationRequested) { throw new TypermediaHandlerFailureException(failure, isRetryable: IsDeadlockVictim(failure)); }
      token.ThrowIfCancellationRequested();
      return result;
   }

   async Task<TResult> RunHandlerAsync<TResult>(Func<Task<TResult>> handler, CancellationToken token)
   {
      token.ThrowIfCancellationRequested();
      TResult result;
      try { result = await handler().caf(); }
      catch(Exception failure) when(!token.IsCancellationRequested) { throw new TypermediaHandlerFailureException(failure, isRetryable: IsDeadlockVictim(failure)); }
      token.ThrowIfCancellationRequested();
      return result;
   }
#pragma warning restore CA1031

   bool IsDeadlockVictim(Exception failure) => _domainDatabaseFailures.Any(it => it.IsDeadlockVictim(failure));

   public static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(
         Scoped.For<RemoteTypermediaCall, IRemoteTypermediaCall>().CreatedBy(() => new RemoteTypermediaCall()),
         Singleton.For<TypermediaHandlerExecutor>()
                  .CreatedBy((TessageHandlerMap handlerMap, IScopeFactory scopeFactory, IComponentSet<ITessagingSqlLayer.IDomainDatabaseFailures> domainDatabaseFailures)
                                => new TypermediaHandlerExecutor(handlerMap, scopeFactory, domainDatabaseFailures)));
}
