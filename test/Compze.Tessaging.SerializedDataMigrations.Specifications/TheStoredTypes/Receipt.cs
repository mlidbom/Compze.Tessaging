using Compze.SerializedData;

namespace Compze.Tessaging.SerializedDataMigrations.Specifications.TheStoredTypes;

public sealed class Receipt : IEquatable<Receipt>
{
   public Receipt(Guid messageId, bool accepted, string? refusalReason)
   {
      MessageId = messageId;
      Accepted = accepted;
      RefusalReason = refusalReason;
   }

   [RenamedFrom("Offer", version: ApplicationBuilds.Version1)] public Guid MessageId { get; }
   [RenamedFrom("Kept", version: ApplicationBuilds.Version1)] public bool Accepted { get; }
   [RenamedFrom("WhyRefused", version: ApplicationBuilds.Version1)] public string? RefusalReason { get; }

   public ReceiptAsOfVersion0 AsOfVersion0() => new(MessageId, Accepted, RefusalReason);

   public bool Equals(Receipt? other) => other is not null && MessageId == other.MessageId && Accepted == other.Accepted && RefusalReason == other.RefusalReason;
   public override bool Equals(object? obj) => Equals(obj as Receipt);
   public override int GetHashCode() => HashCode.Combine(MessageId, Accepted, RefusalReason);
   public override string ToString() => $"{MessageId} {(Accepted ? "accepted" : $"refused: {RefusalReason}")}";
}

public sealed class ReceiptAsOfVersion0
{
   public ReceiptAsOfVersion0(Guid offer, bool kept, string? whyRefused)
   {
      Offer = offer;
      Kept = kept;
      WhyRefused = whyRefused;
   }

   public Guid Offer { get; }
   public bool Kept { get; }
   public string? WhyRefused { get; }

   public Receipt AsOfVersion1() => new(Offer, Kept, WhyRefused);
}
