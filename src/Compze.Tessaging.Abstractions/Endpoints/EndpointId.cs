using System.ComponentModel;
using System.Text.Json.Serialization;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints._private;

namespace Compze.Tessaging.Endpoints;

///<summary>Identifies an endpoint across processes and restarts. Two are equal if their <see cref="Value"/>s are<br/>
/// equal.</summary>
///<remarks>Other endpoints store it, so an endpoint in production must always use the same <see cref="Guid"/>.<br/>
/// System.Text.Json serializes it as the string of its <see cref="Guid"/>, both as a value and as a dictionary<br/>
/// key.</remarks>
[JsonConverter(typeof(EndpointIdJsonConverter))]
[TypeConverter(typeof(EndpointIdTypeConverter))]
public sealed class EndpointId : IEquatable<EndpointId>
{
   ///<summary>Creates an id from <paramref name="value"/>, which must not be <see cref="Guid.Empty"/>.</summary>
   public EndpointId(Guid value) => Value = Argument.Assert(value != Guid.Empty).__(value);

   ///<summary>Creates an id from a new random <see cref="Guid"/>. Use it only for an endpoint that exists no<br/>
   /// longer than its process, such as in a test.</summary>
   public static EndpointId New() => new(Guid.NewGuid());

   ///<summary>The id as a <see cref="Guid"/>.</summary>
   public Guid Value { get; }

   public bool Equals(EndpointId? other) => other is not null && other.Value == Value;
   public override bool Equals(object? obj) => obj is EndpointId other && Equals(other);
   public override int GetHashCode() => Value.GetHashCode();

   ///<summary>The string of <see cref="Value"/>.</summary>
   public override string ToString() => Value.ToString();

   public static bool operator ==(EndpointId? left, EndpointId? right) => Equals(left, right);
   public static bool operator !=(EndpointId? left, EndpointId? right) => !Equals(left, right);
}
