using Compze.DependencyInjection;
using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus._private.Inbox;

sealed class ScheduledTeventPublication(string teventTypeId, string serializedTevent, DateTime earliestHandlingTimeUtc) : Remotable.ExactlyOnce.Tommand
{
   public string TeventTypeId { get; } = teventTypeId;
   public string SerializedTevent { get; private set; } = serializedTevent;
   public DateTime EarliestHandlingTimeUtc { get; } = earliestHandlingTimeUtc;

   internal static ScheduledTeventPublication Create(IExactlyOnceTevent tevent, DateTime earliest, IUnitOfWorkResolver scope)
   {
      var type = scope.Resolve<ITypeMap>().GetId(tevent.GetType());
      scope.Resolve<StoredTypes>().StoreName(type);
      return new ScheduledTeventPublication(type.CanonicalString, scope.Resolve<TessagingSerializer>().SerializeTessage(tevent), earliest);
   }

   internal void SetSerializedTevent(string serializedTevent) => SerializedTevent = serializedTevent;

   internal bool IsTeventTypeRemoved(ITypeMap typeMap) => !typeMap.TryGetId(TeventTypeId, out _);

   internal Task PublishAsync(IUnitOfWorkResolver scope, CancellationToken cancellationToken)
   {
      var type = scope.Resolve<ITypeMap>().GetId(TeventTypeId).Type;
      var tevent = (IExactlyOnceTevent)scope.Resolve<TessagingSerializer>().DeserializeTessage(type, SerializedTevent);
      return scope.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(tevent, cancellationToken);
   }
}
