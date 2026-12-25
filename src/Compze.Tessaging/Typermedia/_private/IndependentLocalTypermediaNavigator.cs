using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.TessageTypes;
using JetBrains.Annotations;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Typermedia._private;

static class IndependentLocalTypermediaNavigatorRegistrar
{
   public static IComponentRegistrar IndependentLocalTypermediaNavigator(this IComponentRegistrar registrar)
      => registrar.Register(_private.IndependentLocalTypermediaNavigator.RegisterWith);
}

[UsedImplicitly] class IndependentLocalTypermediaNavigator : IIndependentLocalTypermediaNavigator
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<IIndependentLocalTypermediaNavigator>()
                                     .CreatedBy((IScopeFactory scopeFactory, UnitOfWorkAdmission admission) => new IndependentLocalTypermediaNavigator(scopeFactory, admission)));

   readonly IScopeFactory _scopeFactory;
   readonly UnitOfWorkAdmission _admission;

   IndependentLocalTypermediaNavigator(IScopeFactory scopeFactory, UnitOfWorkAdmission admission)
   {
      _scopeFactory = scopeFactory;
      _admission = admission;
   }

   public TResult Execute<TTuery, TResult>(IStrictlyLocalTuery<TTuery, TResult> tuery, CancellationToken cancellationToken = default) where TTuery : IStrictlyLocalTuery<TTuery, TResult> where TResult : class
   {
      AssertNoAmbientTransaction();
      return _scopeFactory.ExecuteInIsolatedScope(scope => scope.Resolve<ILocalTypermediaNavigatorSession>().Execute(tuery, cancellationToken));
   }

   public TResult Execute<TResult>(IStrictlyLocalTommand<TResult> tommand, CancellationToken cancellationToken = default) where TResult : class
   {
      AssertNoAmbientTransaction();
      _admission.AssertTommandAdmissionOpen(tommand);
      return _scopeFactory.ExecuteUnitOfWork(unitOfWork =>
      {
         var result = unitOfWork.Resolve<ILocalTypermediaNavigatorSession>().Execute(tommand, cancellationToken);
         RollBackIfCancelled(cancellationToken);
         return result;
      });
   }

   public void Execute(IStrictlyLocalTommand tommand, CancellationToken cancellationToken = default)
   {
      AssertNoAmbientTransaction();
      _admission.AssertTommandAdmissionOpen(tommand);
      _scopeFactory.ExecuteUnitOfWork(unitOfWork =>
      {
         unitOfWork.Resolve<ILocalTypermediaNavigatorSession>().Execute(tommand, cancellationToken);
         RollBackIfCancelled(cancellationToken);
      });
   }

   public async Task<TResult> ExecuteAsync<TTuery, TResult>(IStrictlyLocalTuery<TTuery, TResult> tuery, CancellationToken cancellationToken = default) where TTuery : IStrictlyLocalTuery<TTuery, TResult> where TResult : class
   {
      AssertNoAmbientTransaction();
      return await _scopeFactory.ExecuteInIsolatedScopeAsync(async scope => await scope.Resolve<ILocalTypermediaNavigatorSession>().ExecuteAsync(tuery, cancellationToken).caf()).caf();
   }

   public async Task<TResult> ExecuteAsync<TResult>(IStrictlyLocalTommand<TResult> tommand, CancellationToken cancellationToken = default) where TResult : class
   {
      AssertNoAmbientTransaction();
      _admission.AssertTommandAdmissionOpen(tommand);
      return await _scopeFactory.ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         var result = await unitOfWork.Resolve<ILocalTypermediaNavigatorSession>().ExecuteAsync(tommand, cancellationToken).caf();
         RollBackIfCancelled(cancellationToken);
         return result;
      }).caf();
   }

   public async Task ExecuteAsync(IStrictlyLocalTommand tommand, CancellationToken cancellationToken = default)
   {
      AssertNoAmbientTransaction();
      _admission.AssertTommandAdmissionOpen(tommand);
      await _scopeFactory.ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         await unitOfWork.Resolve<ILocalTypermediaNavigatorSession>().ExecuteAsync(tommand, cancellationToken).caf();
         RollBackIfCancelled(cancellationToken);
      }).caf();
   }

   static void RollBackIfCancelled(CancellationToken cancellationToken) => cancellationToken.ThrowIfCancellationRequested();

   static void AssertNoAmbientTransaction() =>
      State.Assert(Transaction.Current == null,
                   () => $"{nameof(IIndependentLocalTypermediaNavigator)} was called from within an ambient transaction — inside a unit of work. An independent execution runs in its own context; called here it would silently join the caller's transaction instead of standing alone. Navigate through {nameof(ILocalTypermediaNavigatorSession)}, which deliberately joins the caller's unit of work.");
}
