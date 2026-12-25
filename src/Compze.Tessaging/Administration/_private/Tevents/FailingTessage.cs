using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Administration._private.Tevents;

class FailingTessage
{
   readonly Func<string> _getTypeName;

   internal FailingTessage(TessageId id, EndpointId sender, Type type, ITessage? applicationTessage, int failedHandlingAttempts, TimeSpan failingDuration)
      : this(id, sender, type.GetFullNameCompilable, applicationTessage, failedHandlingAttempts, failingDuration) {}

   internal static FailingTessage FromFailedTessage(ITessagingSqlLayer.FailedTessage failed, ITessage? applicationTessage) =>
      new(failed.TessageId, failed.SenderEndpointId, () => failed.Type.Name, applicationTessage, failed.FailedHandlingAttempts, failed.FailingDuration);

   FailingTessage(TessageId id, EndpointId sender, Func<string> getTypeName, ITessage? applicationTessage, int failedHandlingAttempts, TimeSpan failingDuration)
   {
      Id = id;
      Sender = sender;
      _getTypeName = getTypeName;
      Tessage = applicationTessage;
      FailedHandlingAttempts = failedHandlingAttempts;
      FailingDuration = failingDuration;
   }

   internal TessageId Id { get; }
   internal EndpointId Sender { get; }
   internal int FailedHandlingAttempts { get; }
   internal TimeSpan FailingDuration { get; }

   internal string TypeName => _getTypeName();

   internal ITessage? Tessage { get; }
}
