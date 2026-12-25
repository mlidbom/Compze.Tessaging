using Compze.Abstractions;
using Compze.Serialization.Testing;
using Compze.Tessaging.StoredFormats.Specifications.TheStoredTypes;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.StoredFormats.Specifications;

public class What_earlier_builds_of_Tessaging_stored
{
   //todo: Compze's internal stored tessages, such as ScheduledTeventPublication, have no samples: the public API can't build them.
   static readonly EntityId AnOrder = new(Guid.Parse("4c2f8a1e-7b3d-4e9a-8f6c-1d5b2a9e0c37"));

   [XF] public void reads_back_with_nothing_lost() =>
      ISerializationSamples.FromFolder("SerializationSamples",
                                       types => types.MapTypesFromAssemblyContaining<ShipOrder>(),
                                       requireSampleOf: type => type.IsAssignableTo(typeof(IAtLeastOnceTessage)),
                                       declareForeignTypes: types => types.MapTypesFromAssemblyContaining<IExactlyOnceTevent>())
                           .Sample(new CarrierDelayed(carrier: "Posten"))
                           .Sample(PublisherTevent.WrapTevent(new CarrierDelayed(carrier: "Posten")))
                           .Sample(new ShipOrder(AnOrder, carrier: "Posten"))
                           .AssertEachReadsBack();
}
