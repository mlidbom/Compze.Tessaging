using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Administration._private;

interface IAdministrationTessage : ITypermediaTessage
{
   //todo: Pin the administration API's wire contract when increment 3 carries these tessages over the administration bus
   //   (Magnus, 2026-11-28): a specification that round-trips every class implementing this interface through the bus's
   //   serializer, and fails when one's serialized form changes, since a Retry taken from one version of an endpoint must
   //   deserialize in the next. See "Increments" in dev_docs/TODO/tessaging-administration-bus.md.
}
