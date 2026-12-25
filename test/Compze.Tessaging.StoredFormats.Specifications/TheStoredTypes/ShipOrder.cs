using Compze.Abstractions;
using Compze.Tessaging.TessageTypes;
using JetBrains.Annotations;

namespace Compze.Tessaging.StoredFormats.Specifications.TheStoredTypes;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)] //Its members are read and written by Compze's serializer.
sealed class ShipOrder(EntityId order, Option<string> carrier) : Remotable.ExactlyOnce.Tommand
{
   public EntityId Order { get; private set; } = order;
   public Option<string> Carrier { get; private set; } = carrier;
}
