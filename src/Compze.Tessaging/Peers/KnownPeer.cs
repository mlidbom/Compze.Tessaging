using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.Peers;

///<summary>Another endpoint, as this endpoint last discovered it.</summary>
public class KnownPeer
{
   ///<summary>The id of the other endpoint.</summary>
   public EndpointId Id { get; }

   ///<summary>The type ids of the remotable tessage types that the other endpoint handles or subscribes to.</summary>
   public IReadOnlySet<string> HandledTessageTypes { get; }

   readonly ResolvedAdvertisement _resolvedAdvertisement;

   internal KnownPeer(EndpointId id, IReadOnlySet<string> handledTessageTypes, ITypeMap typeMap)
   {
      Id = id;
      HandledTessageTypes = handledTessageTypes;
      _resolvedAdvertisement = new ResolvedAdvertisement(id, handledTessageTypes, typeMap);
   }

   internal bool IsSubscribedTo(IPublisherTevent<IRemotableTevent> wrappedTevent) => IsSubscribedToWrapperType(wrappedTevent.GetType());

   internal bool IsSubscribedToWrapperType(Type publishedWrapperType) => _resolvedAdvertisement.HasMatchingTeventSubscription(publishedWrapperType);

   internal bool CanHandle(Type tessageType) => _resolvedAdvertisement.HasTommandOrTueryHandler(tessageType);
}
