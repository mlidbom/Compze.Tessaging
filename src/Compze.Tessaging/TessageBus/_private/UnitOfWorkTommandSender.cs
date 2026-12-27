using Compze.Tessaging.Validation._internal;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Internals.SystemBX.UsageGuards;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging.TessageTypes;
using JetBrains.Annotations;
using Compze.UnitOfWork;
using Compze.Internals.UnitOfWork;

namespace Compze.Tessaging.TessageBus._private;

static class UnitOfWorkTommandSenderRegistrar
{
   public static IComponentRegistrar UnitOfWorkTommandSender(this IComponentRegistrar registrar)
      => registrar.Register(_private.UnitOfWorkTommandSender.RegisterWith);
}

[UsedImplicitly] class UnitOfWorkTommandSender : IUnitOfWorkTommandSender
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Scoped.For<IUnitOfWorkTommandSender>()
                                  .CreatedBy((TessageHandlerMap handlerMap, TessageHandlerExecutor executor, UnitOfWorkAdmission admission, IOutbox outbox, IInbox inbox, IScopeResolver scopeResolver)
                                                => new UnitOfWorkTommandSender(handlerMap, executor, admission, outbox, inbox, scopeResolver)));

   readonly TessageHandlerMap _handlerMap;
   readonly TessageHandlerExecutor _executor;
   readonly UnitOfWorkAdmission _admission;
   readonly IOutbox _outbox;
   readonly IInbox _inbox;
   readonly IScopeResolver _scopeResolver;
   readonly IUsageGuard _contextGuard;

   public UnitOfWorkTommandSender(TessageHandlerMap handlerMap, TessageHandlerExecutor executor, UnitOfWorkAdmission admission, IOutbox outbox, IInbox inbox, IScopeResolver scopeResolver)
   {
      _handlerMap = handlerMap;
      _executor = executor;
      _admission = admission;
      _outbox = outbox;
      _inbox = inbox;
      _scopeResolver = scopeResolver;
      _contextGuard = new CombinationUsageGuard(new SingleTransactionUsageGuard(this));
   }

   public void Send(IAtLeastOnceTommand tommand, CancellationToken cancellationToken = default)
   {
      Argument.NotNull(tommand);
      _contextGuard.EnsureAccessValid();
      AssertCanSend(tommand);
      cancellationToken.ThrowIfCancellationRequested();
      //The same rule as in SendAsync.
      if(_handlerMap.IsTommandHandlingDeferred(tommand.GetType()))
      {
         TessageInspector.AssertValidToExecuteLocally(tommand);
         AdmitSendingUnitOfWork(tommand);
         _inbox.AdmitSelfSentTommand(tommand);
      }
      else if(_handlerMap.HasTommandHandler(tommand.GetType()))
      {
         TessageInspector.AssertValidToExecuteLocally(tommand);
         _executor.ExecuteTommandHandler(tommand, AdmitSendingUnitOfWork(tommand), SynchronousCall.Send);
      }
      else
      {
         TessageInspector.AssertValidToSendRemote(tommand);
         AdmitSendingUnitOfWork(tommand);
         _outbox.SendTransactionally(tommand, cancellationToken);
      }
   }

   public async Task SendAsync(IAtLeastOnceTommand tommand, CancellationToken cancellationToken = default)
   {
      Argument.NotNull(tommand);
      _contextGuard.EnsureAccessValid();
      AssertCanSend(tommand);
      //If this endpoint handles the tommand, the handler runs at once, in the sender's transaction, unless its registration
      //defers it. The handler map never changes while the endpoint exists, so tommands of a given type are either always or never
      //executed inline. It doesn't vary from send to send.
      if(_handlerMap.IsTommandHandlingDeferred(tommand.GetType()))
      {
         TessageInspector.AssertValidToExecuteLocally(tommand);
         AdmitSendingUnitOfWork(tommand);
         await _inbox.AdmitSelfSentTommandAsync(tommand, cancellationToken).caf();
      }
      else if(_handlerMap.HasTommandHandler(tommand.GetType()))
      {
         TessageInspector.AssertValidToExecuteLocally(tommand);
         await _executor.ExecuteTommandHandlerAsync(tommand, AdmitSendingUnitOfWork(tommand), cancellationToken).caf();
      }
      else
      {
         TessageInspector.AssertValidToSendRemote(tommand);
         AdmitSendingUnitOfWork(tommand);
         await _outbox.SendTransactionallyAsync(tommand, cancellationToken).caf();
      }
   }

   IUnitOfWorkResolver AdmitSendingUnitOfWork(IAtLeastOnceTommand tommand)
   {
      var unitOfWork = IUnitOfWorkResolver.JoinAmbientTransaction(_scopeResolver);
      _admission.Admit(unitOfWork, tommand);
      return unitOfWork;
   }

   static void AssertCanSend(IAtLeastOnceTommand tommand) =>
      State.Assert(tommand is IExactlyOnceTommand || tommand is not IMustBeHandledTransactionally,
                   $"{tommand.GetType()} requires transactional handling and must declare {nameof(IExactlyOnceTommand)}.");

}
