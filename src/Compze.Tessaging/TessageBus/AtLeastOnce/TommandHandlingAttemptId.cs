namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>Identifies a handling attempt: the id of the tommand, which is the same for all its attempts, and the<br/>
/// number of the attempt, which starts at 1.</summary>
public sealed class TommandHandlingAttemptId : IEquatable<TommandHandlingAttemptId>
{
   internal TommandHandlingAttemptId(TessageId tommandId, int number) => (TommandId, Number) = (tommandId, number);
   ///<summary>The id of the tommand.</summary>
   public TessageId TommandId { get; }
   ///<summary>The number of the attempt. The first is 1.</summary>
   public int Number { get; }

   public bool Equals(TommandHandlingAttemptId? other) => other != null && Number == other.Number && TommandId == other.TommandId;
   public override bool Equals(object? obj) => obj is TommandHandlingAttemptId other && Equals(other);
   public override int GetHashCode() => HashCode.Combine(TommandId, Number);
   public override string ToString() => $"{TommandId}, attempt {Number}";
   public static bool operator ==(TommandHandlingAttemptId? left, TommandHandlingAttemptId? right) => Equals(left, right);
   public static bool operator !=(TommandHandlingAttemptId? left, TommandHandlingAttemptId? right) => !Equals(left, right);
}
