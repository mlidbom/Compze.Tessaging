using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus._private.Outbox;

interface IOutbox : IExactlyOnceTeventDeliveryLeg
{
    Task StartAsync();
    Task StopAsync();

    Task SendTransactionallyAsync(IAtLeastOnceTommand tommand, CancellationToken cancellationToken);

    void SendTransactionally(IAtLeastOnceTommand tommand, CancellationToken cancellationToken);
}
