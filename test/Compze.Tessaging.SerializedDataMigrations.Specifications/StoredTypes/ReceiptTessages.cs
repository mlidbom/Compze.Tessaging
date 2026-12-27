using Compze.Tessaging;
using Compze.Tessaging.TessageTypes;
using JetBrains.Annotations;

// ReSharper disable MemberCanBeInternal Read and written by Compze's serializer.

namespace Compze.Tessaging.SerializedDataMigrations.Specifications.StoredTypes;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed class FileReceipt(Receipt receipt) : Remotable.ExactlyOnce.Tommand
{
   public Receipt Receipt { get; private set; } = receipt;
}

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed class FileReceiptVersion0(ReceiptVersion0 receipt) : Remotable.ExactlyOnce.Tommand
{
   public ReceiptVersion0 Receipt { get; private set; } = receipt;
}

public interface IReceiptTevent : IExactlyOnceTevent;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed class ReceiptFiled(Receipt receipt) : IReceiptTevent
{
   public TessageId Id { get; private set; } = TessageId.New();
   public Receipt Receipt { get; private set; } = receipt;
}

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed class ReceiptFiledVersion0(ReceiptVersion0 receipt) : IReceiptTevent
{
   public TessageId Id { get; private set; } = TessageId.New();
   public ReceiptVersion0 Receipt { get; private set; } = receipt;
}
