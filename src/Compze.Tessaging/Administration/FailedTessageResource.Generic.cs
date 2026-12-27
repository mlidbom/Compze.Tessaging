using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.SqlLayer;

namespace Compze.Tessaging.Administration;

///<summary>A <see cref="FailedTessageResource"/> with the deserialized tessage.</summary>
public sealed class FailedTessageResource<TTessage> : FailedTessageResource where TTessage : ITessage
{
   internal FailedTessageResource(ITessagingSqlLayer.FailedTessage failed, EndpointId endpoint, TTessage tessage) : base(failed, endpoint) => Tessage = tessage;

   ///<summary>The tessage. For a tevent, the tevent itself, without its wrapper.</summary>
   public TTessage Tessage { get; }
}
