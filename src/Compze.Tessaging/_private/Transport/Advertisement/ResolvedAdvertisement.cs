using Compze.Internals.Contracts;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Transport.Advertisement;

class ResolvedAdvertisement
{
   readonly List<Type> _teventSubscriptions = [];
   readonly HashSet<Type> _durableTommands = [];
   readonly HashSet<Type> _typermediaTommands = [];
   readonly HashSet<Type> _tueries = [];

   internal ResolvedAdvertisement(EndpointInformation advertisement, ITypeMap typeMap) : this(advertisement.Id, advertisement.HandledTessageTypes, typeMap) {}

   internal ResolvedAdvertisement(EndpointId advertiser, IEnumerable<string> advertisedTypeIdStrings, ITypeMap typeMap)
   {
      foreach(var typeIdString in advertisedTypeIdStrings)
      {
         if(!typeMap.TryGetId(typeIdString, out var typeId)) continue;

         var tessageType = typeId.Type;
         if(tessageType.Is<ITevent>())
         {
            //IPublisherTevent is covariant, so this asserts that the subscription can match only remotable tevents. How a
            //matching tevent is delivered is not determined here, but by the type of the published tevent (see
            //IUnitOfWorkTeventPublisher).
            State.Assert(tessageType.Is<IPublisherTevent<IRemotableTevent>>(),
                         $"Endpoint {advertiser} advertises a subscription to the tevent type {tessageType.FullName}, to which no tevents can be routed. An endpoint can advertise only subscriptions to wrappers of remotable tevent types ({nameof(IPublisherTevent<>)}<{nameof(IRemotableTevent)}>).");
            _teventSubscriptions.Add(tessageType);
         } else if(tessageType.Is<IRemotableTypermediaTommand>())
         {
            _typermediaTommands.Add(tessageType);
         } else if(tessageType.Is<IRemotableTuery<object>>())
         {
            _tueries.Add(tessageType);
         } else
         {
            State.Assert(tessageType.Is<IAtLeastOnceTommand>(),
                         $"Endpoint {advertiser} advertises the tessage type {tessageType.FullName}, to which no tessages can be routed. TessageBus tommands require durable delivery, so they must implement {nameof(IAtLeastOnceTommand)}. See src/Compze.Tessaging/dev_docs/tevent-delivery-model.md.");
            _durableTommands.Add(tessageType);
         }
      }
   }

   internal IReadOnlyList<Type> TeventSubscriptions => _teventSubscriptions;

   internal IReadOnlySet<Type> DurableTommands => _durableTommands;

   internal IReadOnlySet<Type> TypermediaTommands => _typermediaTommands;

   internal IReadOnlySet<Type> Tueries => _tueries;

   internal bool HasMatchingTeventSubscription(Type publishedWrapperType) => _teventSubscriptions.Any(subscription => subscription.IsAssignableFrom(publishedWrapperType));

   internal bool HasTommandOrTueryHandler(Type tessageType) =>
      _durableTommands.Contains(tessageType) || _typermediaTommands.Contains(tessageType) || _tueries.Contains(tessageType);
}
