using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Specifications.Administration;

public sealed class InvalidDeserializedIdentityTommand : Remotable.ExactlyOnce.Tommand, ITessageWithIdentity
{
   internal const string FailureMessage = "The tommand's identity is unavailable after deserialization.";
   bool _identityIsAvailable;
   public static InvalidDeserializedIdentityTommand Create() => new() { _identityIsAvailable = true };

   TessageId ITessageWithIdentity.Id => _identityIsAvailable ? Id : throw new InvalidOperationException(FailureMessage);
}
