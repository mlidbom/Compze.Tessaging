using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

interface IBestEffortTeventDeliveryLeg
{
   void PublishBestEffort(IPublisherTevent<IRemotableTevent> wrappedTevent);
}
