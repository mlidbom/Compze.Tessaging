
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Validation._private;

namespace Compze.Tessaging.Validation._internal;

static class TessageInspector
{
   public static void AssertValidForSubscription<TTessage>() => TessageTypeInspector.AssertValidForSubscription(typeof(TTessage));

   public static void AssertValid<TTessage>() => TessageTypeInspector.AssertValid(typeof(TTessage));

   public static void AssertValidToSendRemote(ITessage tessage) => TessageValidator.AssertValidToSendRemote(tessage);

   public static void AssertValidToExecuteLocally(ITessage tessage) => TessageValidator.AssertValidToExecuteLocally(tessage);
}
