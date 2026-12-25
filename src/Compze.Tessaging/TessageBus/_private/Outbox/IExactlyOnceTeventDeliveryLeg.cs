using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus._private.Outbox;

interface IExactlyOnceTeventDeliveryLeg
{
   Task PublishTransactionallyAsync(IPublisherTevent<IExactlyOnceTevent> wrappedTevent, CancellationToken cancellationToken);

   void PublishTransactionally(IPublisherTevent<IExactlyOnceTevent> wrappedTevent);
}
