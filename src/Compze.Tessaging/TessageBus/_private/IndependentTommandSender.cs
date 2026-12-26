using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.TessageTypes;
using JetBrains.Annotations;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus._private;

static class IndependentTommandSenderRegistrar
{
   public static IComponentRegistrar IndependentTommandSender(this IComponentRegistrar registrar)
      => registrar.Register(_private.IndependentTommandSender.RegisterWith);
}

[UsedImplicitly] class IndependentTommandSender : IIndependentTommandSender
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<IIndependentTommandSender>()
                                     .CreatedBy((IScopeFactory scopeFactory) => new IndependentTommandSender(scopeFactory)));

   readonly IScopeFactory _scopeFactory;

   IndependentTommandSender(IScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

   public void Send(IAtLeastOnceTommand tommand, CancellationToken cancellationToken = default)
   {
      AssertNoAmbientTransaction();
      _scopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTommandSender>().Send(tommand, cancellationToken));
   }

   public async Task SendAsync(IAtLeastOnceTommand tommand, CancellationToken cancellationToken = default)
   {
      AssertNoAmbientTransaction();
      await _scopeFactory.ExecuteUnitOfWorkAsync(async unitOfWork => await unitOfWork.Resolve<IUnitOfWorkTommandSender>().SendAsync(tommand, cancellationToken).caf()).caf();
   }

   static void AssertNoAmbientTransaction() =>
      State.Assert(Transaction.Current == null,
                   () => $"{nameof(IIndependentTommandSender)} was called within an ambient transaction, such as that of a unit of work. It must send in its own unit of work, but here it would join the caller's transaction. Use {nameof(IUnitOfWorkTommandSender)} to send within the caller's unit of work.");
}
