using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.TessageTypes;
using JetBrains.Annotations;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus._private;

static class IndependentTeventPublisherRegistrar
{
   public static IComponentRegistrar IndependentTeventPublisher(this IComponentRegistrar registrar)
      => registrar.Register(_private.IndependentTeventPublisher.RegisterWith);
}

[UsedImplicitly] class IndependentTeventPublisher : IIndependentTeventPublisher
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<IIndependentTeventPublisher>()
                                     .CreatedBy((IScopeFactory scopeFactory) => new IndependentTeventPublisher(scopeFactory)));

   readonly IScopeFactory _scopeFactory;

   IndependentTeventPublisher(IScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

   public void Publish(ITevent tevent)
   {
      AssertNoAmbientTransaction();
      _scopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(tevent));
   }

   public async Task PublishAsync(ITevent tevent, CancellationToken cancellationToken = default)
   {
      AssertNoAmbientTransaction();
      await _scopeFactory.ExecuteUnitOfWorkAsync(async unitOfWork => await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(tevent, cancellationToken).caf()).caf();
   }

   static void AssertNoAmbientTransaction() =>
      State.Assert(Transaction.Current == null,
                   () => $"{nameof(IIndependentTeventPublisher)} was called within an ambient transaction, such as that of a unit of work. It must publish in its own unit of work, but here it would join the caller's transaction. Use {nameof(IUnitOfWorkTeventPublisher)} to publish within the caller's unit of work.");
}
