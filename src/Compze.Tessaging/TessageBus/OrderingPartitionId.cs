using Compze.Abstractions;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.TessageBus;

///<summary>Identifies an ordering partition: a set of tessages that an endpoint handles one at a time, in the<br/>
/// order it received them. See <see cref="ExactlyOnceEndpointBuilder.PartitionHandlingOrderBy"/>.</summary>
///<remarks>Usually the id of what the tessages concern, such as a taggregate. Ids created from equal<br/>
/// <see cref="Guid"/>s are equal, also if one was created from an <see cref="EntityId"/>. An id created with<br/>
/// <see cref="FromName"/> never equals one created from a <see cref="Guid"/>.</remarks>
public readonly struct OrderingPartitionId : IEquatable<OrderingPartitionId>
{
   readonly Guid _id;
   readonly string? _name;

   OrderingPartitionId(Guid id, string? name)
   {
      _id = id;
      _name = name;
   }

   ///<summary>The partition of what <paramref name="id"/> identifies.</summary>
   public static OrderingPartitionId FromGuid(Guid id) => new(id, name: null);

   ///<summary>The partition of the entity that <paramref name="id"/> identifies, such as a taggregate.</summary>
   public static OrderingPartitionId FromEntityId(EntityId id) => FromGuid(Argument.NotNull(id).__(id).Value);

   ///<summary>The same as <see cref="FromGuid"/>.</summary>
   public static implicit operator OrderingPartitionId(Guid id) => FromGuid(id);

   ///<summary>The partition named <paramref name="name"/>. Use it for tessages that concern nothing with a<br/>
   /// <see cref="Guid"/> as its id, such as all tessages of one type.</summary>
   public static OrderingPartitionId FromName(string name) => new(Guid.Empty, Argument.NotNull(name).__(name));

   ///<inheritdoc/>
   public bool Equals(OrderingPartitionId other) => _id == other._id && string.Equals(_name, other._name, StringComparison.Ordinal);

   ///<inheritdoc/>
   public override bool Equals(object? obj) => obj is OrderingPartitionId other && Equals(other);

   ///<inheritdoc/>
   public override int GetHashCode() => HashCode.Combine(_id, _name is null ? 0 : StringComparer.Ordinal.GetHashCode(_name));

   ///<summary>Whether <paramref name="left"/> and <paramref name="right"/> identify the same partition.</summary>
   public static bool operator ==(OrderingPartitionId left, OrderingPartitionId right) => left.Equals(right);

   ///<summary>Whether <paramref name="left"/> and <paramref name="right"/> identify different partitions.</summary>
   public static bool operator !=(OrderingPartitionId left, OrderingPartitionId right) => !left.Equals(right);

   ///<summary>The name of the partition, or the text of its id if it has no name.</summary>
   public override string ToString() => _name ?? _id.ToString();
}
