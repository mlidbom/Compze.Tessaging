using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus._private;

partial class UnitOfWorkTeventPublisher
{
   abstract class RemoteDelivery
   {
      internal abstract void Deliver();
      internal abstract Task DeliverAsync(CancellationToken cancellationToken);

      internal sealed class ExactlyOnce : RemoteDelivery
      {
         readonly IExactlyOnceTeventDeliveryLeg _leg;
         readonly IPublisherTevent<IExactlyOnceTevent> _wrappedTevent;

         internal ExactlyOnce(IExactlyOnceTeventDeliveryLeg leg, IPublisherTevent<IExactlyOnceTevent> wrappedTevent)
         {
            _leg = leg;
            _wrappedTevent = wrappedTevent;
         }

         internal override void Deliver() => _leg.PublishTransactionally(_wrappedTevent);

         internal override Task DeliverAsync(CancellationToken cancellationToken) => _leg.PublishTransactionallyAsync(_wrappedTevent, cancellationToken);
      }

      internal sealed class BestEffort : RemoteDelivery
      {
         readonly IBestEffortTeventDeliveryLeg _leg;
         readonly IPublisherTevent<IRemotableTevent> _wrappedTevent;

         internal BestEffort(IBestEffortTeventDeliveryLeg leg, IPublisherTevent<IRemotableTevent> wrappedTevent)
         {
            _leg = leg;
            _wrappedTevent = wrappedTevent;
         }

         internal override void Deliver() => _leg.PublishBestEffort(_wrappedTevent);

         internal override Task DeliverAsync(CancellationToken cancellationToken)
         {
            Deliver();
            return Task.CompletedTask;
         }
      }
   }
}
