using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.TessageTypes;
using Compze.Threading.Tasks;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine._private;

class TessageHandlerExecutor
{
   readonly TessageHandlerMap _handlerMap;
   readonly IScopeFactory _scopeFactory;

   internal TessageHandlerExecutor(TessageHandlerMap handlerMap, IScopeFactory scopeFactory)
   {
      _handlerMap = handlerMap;
      _scopeFactory = scopeFactory;
   }

   public void ExecuteTeventHandlers(IPublisherTevent<ITevent> wrappedTevent, IUnitOfWorkResolver unitOfWork, SynchronousCall call)
   {
      var registrations = _handlerMap.GetMatchingTeventHandlerRegistrations(wrappedTevent.GetType());
      call.AssertSynchronousTeventHandlers(registrations, wrappedTevent.Tevent);
      foreach(var registration in registrations)
         registration.Handler.Run(wrappedTevent, unitOfWork);
   }

   public async Task ExecuteTeventHandlersAsync(IPublisherTevent<ITevent> wrappedTevent, IUnitOfWorkResolver unitOfWork, CancellationToken cancellationToken)
   {
      foreach(var registration in _handlerMap.GetMatchingTeventHandlerRegistrations(wrappedTevent.GetType()))
         await registration.Handler.RunAsync(wrappedTevent, unitOfWork, cancellationToken).caf();
   }

   public async Task ExecuteTeventHandlersInOwnUnitOfWorkAsync(IPublisherTevent<ITevent> wrappedTevent, CancellationToken cancellationToken) =>
      await _scopeFactory.ExecuteUnitOfWorkAsync(async unitOfWork => await ExecuteTeventHandlersAsync(wrappedTevent, unitOfWork, cancellationToken).caf()).caf();

   public void ExecuteTommandHandler(ITommand tommand, IUnitOfWorkResolver unitOfWork, SynchronousCall call)
   {
      var handler = _handlerMap.GetRegisteredVoidTommandHandler(tommand.GetType());
      call.AssertSynchronousHandler(tommand.GetType(), handler.IsSynchronous);
      handler.Run(tommand, unitOfWork);
   }

   public Task ExecuteTommandHandlerAsync(ITommand tommand, IUnitOfWorkResolver unitOfWork, CancellationToken cancellationToken) =>
      _handlerMap.GetRegisteredVoidTommandHandler(tommand.GetType()).RunAsync(tommand, unitOfWork, cancellationToken);

   public TResult ExecuteTommandHandler<TResult>(ITommand<TResult> tommand, IUnitOfWorkResolver unitOfWork, SynchronousCall call) where TResult : class
   {
      var handler = _handlerMap.GetRegisteredTommandHandlerWithResult(tommand.GetType());
      call.AssertSynchronousHandler(tommand.GetType(), handler.IsSynchronous);
      return (TResult)handler.Run(tommand, unitOfWork);
   }

   public async Task<TResult> ExecuteTommandHandlerAsync<TResult>(ITommand<TResult> tommand, IUnitOfWorkResolver unitOfWork, CancellationToken cancellationToken) where TResult : class =>
      (TResult)await _handlerMap.GetRegisteredTommandHandlerWithResult(tommand.GetType()).RunAsync(tommand, unitOfWork, cancellationToken).caf();

   public TResult ExecuteTueryHandler<TResult>(ITuery<TResult> tuery, IScopeResolver scope, SynchronousCall call) where TResult : class
   {
      var handler = _handlerMap.GetRegisteredTueryHandler(tuery.GetType());
      call.AssertSynchronousHandler(tuery.GetType(), handler.IsSynchronous);
      return (TResult)handler.Run(tuery, scope);
   }

   public async Task<TResult> ExecuteTueryHandlerAsync<TResult>(ITuery<TResult> tuery, IScopeResolver scope, CancellationToken cancellationToken) where TResult : class =>
      (TResult)await _handlerMap.GetRegisteredTueryHandler(tuery.GetType()).RunAsync(tuery, scope, cancellationToken).caf();
}
