using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

sealed class OrderingPartitioner
{
   readonly Func<IAtLeastOnceTessage, OrderingPartitionId?>? _partitioner;
   readonly EndpointConfiguration _configuration;
   readonly FatalFailures _fatalFailures;

   internal OrderingPartitioner(Func<IAtLeastOnceTessage, OrderingPartitionId?>? partitioner, EndpointConfiguration configuration, FatalFailures fatalFailures)
   {
      _partitioner = partitioner;
      _configuration = configuration;
      _fatalFailures = fatalFailures;
   }

   internal HandlingOrderScope GetHandlingOrderScope(TransportTessage.Incoming tessage, HandlingOrderScope defaultScope)
   {
      if(_partitioner == null || !tessage.TryReadApplicationTessageWithoutCaching(out var applicationTessage)) return defaultScope;

      return FindPartition((IAtLeastOnceTessage)applicationTessage, tessage) is {} partition
                ? HandlingOrderScope.ForPartition(partition)
                : defaultScope;
   }

   OrderingPartitionId? FindPartition(IAtLeastOnceTessage applicationTessage, TransportTessage.Incoming tessage)
   {
      try
      {
         return _partitioner!(applicationTessage);
      }
      catch(Exception partitionerException)
      {
         var failure = new InvalidOperationException(
            $"The ordering partitioner of the endpoint {_configuration.Name} threw about the tessage {tessage.TessageId} of the type {tessage.TessageTypeId.Type.FullName}, so the endpoint stops. "
          + "The partitioner decides the order the endpoint handles its tessages in, and must return a result for every tessage it is called for: fix it, and start the endpoint again. "
          + "A tessage that arrived waits in the inbox until then. One the endpoint sent itself was not sent: the unit of work that sent it rolled back.",
            partitionerException);
         _fatalFailures.Report(failure);
         throw failure;
      }
   }
}
