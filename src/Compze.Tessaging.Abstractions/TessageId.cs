using System.ComponentModel;
using System.Text.Json.Serialization;
using Compze.Internals.Contracts;
using Compze.Tessaging._private;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging;

///<summary>Identifies a tessage. Two are equal if their <see cref="Value"/>s are equal. See<br/>
/// <see cref="ITessageWithIdentity.Id"/>.</summary>
///<remarks>System.Text.Json serializes it as the string of its <see cref="Guid"/>, both as a value and as a<br/>
/// dictionary key.</remarks>
[JsonConverter(typeof(TessageIdJsonConverter))]
[TypeConverter(typeof(TessageIdTypeConverter))]
public sealed class TessageId : IEquatable<TessageId>
{
   ///<summary>Creates an id from <paramref name="value"/>, which must not be <see cref="Guid.Empty"/>.</summary>
   public TessageId(Guid value) => Value = Argument.Assert(value != Guid.Empty).__(value);

   ///<summary>Creates an id from a new version 7 <see cref="Guid"/>, which is ordered by time.</summary>
   public static TessageId New() => new(Guid.CreateVersion7());

   ///<summary>The id as a <see cref="Guid"/>.</summary>
   public Guid Value { get; }

   public bool Equals(TessageId? other) => other is not null && other.Value == Value;
   public override bool Equals(object? obj) => obj is TessageId other && Equals(other);
   public override int GetHashCode() => Value.GetHashCode();

   ///<summary>The string of <see cref="Value"/>.</summary>
   public override string ToString() => Value.ToString();

   public static bool operator ==(TessageId? left, TessageId? right) => Equals(left, right);
   public static bool operator !=(TessageId? left, TessageId? right) => !Equals(left, right);
}
