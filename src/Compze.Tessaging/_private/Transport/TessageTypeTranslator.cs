using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging._private.Transport;

static class TessageTypeTranslator
{
   public static TransportTessageType TransportTessageType(this Type tessageType)
   {
      if(tessageType.Is<IPublisherTevent<IExactlyOnceTevent>>())
         return Transport.TransportTessageType.ExactlyOnceTevent;
      if(tessageType.Is<IPublisherTevent<IRemotableTevent>>()) //Checked after the exactly-once tevents, because their wrappers match this too. A best-effort tevent is a remotable tevent that is not exactly-once.
         return Transport.TransportTessageType.BestEffortTevent;
      //Exactly-once tommands and all other at-least-once tommands use the same deduplicated stream. The type of the tommand
      //determines how it is handled after admission.
      if(tessageType.Is<IAtLeastOnceTommand>())
         return Transport.TransportTessageType.ExactlyOnceTommand;
      throw new ArgumentOutOfRangeException(nameof(tessageType), tessageType, "Neither an exactly-once tevent, a best-effort tevent nor an at-least-once tommand.");
   }
}
