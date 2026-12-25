using Compze.Internals.Contracts;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.Routing;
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
            //Covariance determines whether the tevents a subscription matches may travel remotely at all. Which delivery leg a
            //matching tevent travels is not routing's concern: the published tevent's own type decides that (see IUnitOfWorkTeventPublisher).
            State.Assert(tessageType.Is<IPublisherTevent<IRemotableTevent>>(),
                         $"Endpoint {advertiser} advertises the tevent subscription {tessageType.FullName}, which no route can serve: an advertised tevent subscription is the wrapper type matching every wrapping of a remotable tevent type ({nameof(IPublisherTevent<>)}<{nameof(IRemotableTevent)}>). Every advertised type must get a route — a subscription must never be silently dropped.");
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
                         $"Endpoint {advertiser} advertises the tessage type {tessageType.FullName}, which no route can serve: TessageBus tommands require durable delivery ({nameof(IAtLeastOnceTommand)} — see src/Compze.Tessaging/dev_docs/tevent-delivery-model.md). Every advertised type must get a route — a subscription must never be silently dropped.");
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
