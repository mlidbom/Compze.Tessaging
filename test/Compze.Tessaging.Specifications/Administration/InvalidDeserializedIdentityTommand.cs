using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Specifications.Administration;

public sealed class InvalidDeserializedIdentityTommand : Remotable.ExactlyOnce.Tommand, ITessageWithIdentity
{
   internal const string FailureMessage = "The tommand's identity is unavailable after deserialization.";
   bool _isIdentityAvailable;
   public static InvalidDeserializedIdentityTommand Create() => new() { _isIdentityAvailable = true };

   TessageId ITessageWithIdentity.Id => _isIdentityAvailable ? Id : throw new InvalidOperationException(FailureMessage);
}
