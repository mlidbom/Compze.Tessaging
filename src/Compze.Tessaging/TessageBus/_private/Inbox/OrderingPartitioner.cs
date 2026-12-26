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
            $"The ordering partitioner of the endpoint {_configuration.Name} threw an exception for the tessage {tessage.TessageId} of the type {tessage.TessageTypeId.Type.FullName}, so the endpoint stops. "
          + "The endpoint needs the partitioner's result for each tessage to determine the order in which it handles them. Fix the partitioner, and start the endpoint again. "
          + "If the tessage came from another endpoint, it waits in the inbox until then. If the endpoint sent it to itself, it was not sent, because the unit of work that sent it was rolled back.",
            partitionerException);
         _fatalFailures.Report(failure);
         throw failure;
      }
   }
}
