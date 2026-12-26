using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Internals.Contracts;
using Compze.Tessaging.TessageBus._private.AtLeastOnce;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Engine.Exceptions;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine.HandlerRegistration;

///<summary>Contains the registered tessage handlers of an endpoint, or of a container with a LocalTessagingEngine.<br/>
/// It does not change once it is built.</summary>
public class TessageHandlerMap
{
   readonly IReadOnlyList<TeventHandlerRegistration> _teventHandlers;
   readonly IReadOnlyDictionary<Type, NonTransactionalTommandRegistration> _nonTransactionalTommands;
   readonly IReadOnlyDictionary<Type, VoidTommandHandlerRegistration> _voidTommandHandlers;
   readonly IReadOnlyDictionary<Type, TommandHandlerWithResult<IUnitOfWorkResolver>> _tommandHandlersWithResults;
   readonly IReadOnlyDictionary<Type, TessageHandler<ITommand, IScopeResolver>> _nonTransactionalTypermediaVoidTommandHandlers;
   readonly IReadOnlyDictionary<Type, TommandHandlerWithResult<IScopeResolver>> _nonTransactionalTypermediaTommandHandlersWithResults;
   readonly IReadOnlyDictionary<Type, TessageHandlerWithResult<ITuery, IScopeResolver, object>> _tueryHandlers;
   readonly IReadOnlyList<Type> _subscribedTeventTypes;
   readonly bool _allowsMissingDependencies;
   readonly ITypeMap _typeMap;

   readonly Lazy<ISet<TypeId>> _handledRemoteTessageBusTypeIds;
   readonly Lazy<ISet<TypeId>> _handledRemoteTypermediaTypeIds;

   internal TessageHandlerMap(IReadOnlyList<TeventHandlerRegistration> teventHandlers,
                                 IReadOnlyList<TeventObserverRegistration> teventObservers,
                                 IReadOnlyList<Type> dynamicObserverSubscriptionTypes,
                                 IReadOnlyDictionary<Type, NonTransactionalTommandRegistration> nonTransactionalTommands,
                                 IReadOnlyDictionary<Type, VoidTommandHandlerRegistration> voidTommandHandlers,
                                 IReadOnlyDictionary<Type, TommandHandlerWithResult<IUnitOfWorkResolver>> tommandHandlersWithResults,
                                 IReadOnlyDictionary<Type, TessageHandler<ITommand, IScopeResolver>> nonTransactionalTypermediaVoidTommandHandlers,
                                 IReadOnlyDictionary<Type, TommandHandlerWithResult<IScopeResolver>> nonTransactionalTypermediaTommandHandlersWithResults,
                                 IReadOnlyDictionary<Type, TessageHandlerWithResult<ITuery, IScopeResolver, object>> tueryHandlers,
                                 IReadOnlyList<Type> subscribedTeventTypes,
                                 bool allowsMissingDependencies,
                                 ITypeMap typeMap)
   {
      _teventHandlers = teventHandlers;
      TeventObserverRegistrations = teventObservers;
      DynamicObserverSubscriptionTypes = dynamicObserverSubscriptionTypes;
      _nonTransactionalTommands = nonTransactionalTommands;
      _voidTommandHandlers = voidTommandHandlers;
      _tommandHandlersWithResults = tommandHandlersWithResults;
      _nonTransactionalTypermediaVoidTommandHandlers = nonTransactionalTypermediaVoidTommandHandlers;
      _nonTransactionalTypermediaTommandHandlersWithResults = nonTransactionalTypermediaTommandHandlersWithResults;
      _tueryHandlers = tueryHandlers;
      _subscribedTeventTypes = subscribedTeventTypes;
      _allowsMissingDependencies = allowsMissingDependencies;
      _typeMap = typeMap;
      //Computed when first used, and only once. The computation asserts that every advertised type has a type-id mapping. An
      //engine that is only used locally advertises nothing, so it must not have to map types that it never sends.
      _handledRemoteTessageBusTypeIds = new Lazy<ISet<TypeId>>(ComputeHandledRemoteTessageBusTypeIds);
      _handledRemoteTypermediaTypeIds = new Lazy<ISet<TypeId>>(ComputeHandledRemoteTypermediaTypeIds);
   }

   ///<summary>The tevent handlers whose subscriptions match <paramref name="wrapperTeventType"/>, in the order<br/>
   /// they were registered. Observers are not included.</summary>
   ///<param name="wrapperTeventType">The type of the <see cref="IPublisherTevent{TTevent}"/> that wraps the<br/>
   /// tevent.</param>
   public IReadOnlyList<Func<ITevent, IUnitOfWorkResolver, CancellationToken, Task>> GetTeventHandlers(Type wrapperTeventType) =>
      [..GetMatchingTeventHandlerRegistrations(wrapperTeventType).Select(it => (Func<ITevent, IUnitOfWorkResolver, CancellationToken, Task>)it.Handler.RunAsync)];

   //performance: Use static caching trick.
   internal IReadOnlyList<TeventHandlerRegistration> GetMatchingTeventHandlerRegistrations(Type wrapperTeventType) =>
      [.._teventHandlers.Where(it => it.IsMatchingWrapperType(wrapperTeventType))];

   internal IReadOnlyList<TeventObserverRegistration> TeventObserverRegistrations { get; }

   internal IReadOnlyList<Type> DynamicObserverSubscriptionTypes { get; }

   ///<summary>The handler of <paramref name="tommandType"/>, a tommand type without a result whose handler runs in<br/>
   /// a unit of work.</summary>
   ///<exception cref="NoHandlerException">No such handler is registered.</exception>
   public Func<ITommand, IUnitOfWorkResolver, CancellationToken, Task> GetVoidTommandHandler(Type tommandType) => GetRegisteredVoidTommandHandler(tommandType).RunAsync;

   ///<summary>The handler of <paramref name="tommandType"/>, a tommand type with a result whose handler runs in a<br/>
   /// unit of work.</summary>
   ///<exception cref="NoHandlerException">No such handler is registered.</exception>
   public Func<ITommand, IUnitOfWorkResolver, CancellationToken, Task<object>> GetTommandHandlerWithResult(Type tommandType) => GetRegisteredTommandHandlerWithResult(tommandType).RunAsync;

   ///<summary>The handler of <paramref name="tueryType"/>.</summary>
   ///<exception cref="NoHandlerException">No such handler is registered.</exception>
   public Func<ITuery, IScopeResolver, CancellationToken, Task<object>> GetTueryHandler(Type tueryType) => GetRegisteredTueryHandler(tueryType).RunAsync;

   internal TessageHandler<ITommand, IUnitOfWorkResolver> GetRegisteredVoidTommandHandler(Type tommandType) =>
      _voidTommandHandlers.TryGetValue(tommandType, out var registration) ? registration.Handler : throw new NoHandlerException(tommandType);

   internal TessageHandlerWithResult<ITommand, IUnitOfWorkResolver, object> GetRegisteredTommandHandlerWithResult(Type tommandType) =>
      _tommandHandlersWithResults.TryGetValue(tommandType, out var registration) ? registration.Handler : throw new NoHandlerException(tommandType);

   internal TessageHandler<ITommand, IScopeResolver> GetNonTransactionalTypermediaVoidTommandHandler(Type tommandType) =>
      _nonTransactionalTypermediaVoidTommandHandlers.TryGetValue(tommandType, out var handler) ? handler : throw new NoHandlerException(tommandType);

   internal TessageHandlerWithResult<ITommand, IScopeResolver, object> GetNonTransactionalTypermediaTommandHandlerWithResult(Type tommandType) =>
      _nonTransactionalTypermediaTommandHandlersWithResults.TryGetValue(tommandType, out var registration) ? registration.Handler : throw new NoHandlerException(tommandType);

   internal bool IsVoidTypermediaTommandHandlerSynchronous(Type tommandType) =>
      tommandType.Is<INonTransactionalTypermediaTommand>()
         ? GetNonTransactionalTypermediaVoidTommandHandler(tommandType).IsSynchronous
         : GetRegisteredVoidTommandHandler(tommandType).IsSynchronous;

   internal bool IsTypermediaTommandHandlerWithResultSynchronous(Type tommandType) =>
      tommandType.Is<INonTransactionalTypermediaTommand>()
         ? GetNonTransactionalTypermediaTommandHandlerWithResult(tommandType).IsSynchronous
         : GetRegisteredTommandHandlerWithResult(tommandType).IsSynchronous;

   internal TessageHandlerWithResult<ITuery, IScopeResolver, object> GetRegisteredTueryHandler(Type tueryType) =>
      _tueryHandlers.TryGetValue(tueryType, out var handler) ? handler : throw new NoHandlerException(tueryType);

   internal bool HasTommandHandler(Type tommandType) => _nonTransactionalTommands.ContainsKey(tommandType)
                                                  || _voidTommandHandlers.ContainsKey(tommandType)
                                                  || _tommandHandlersWithResults.ContainsKey(tommandType)
                                                  || _nonTransactionalTypermediaVoidTommandHandlers.ContainsKey(tommandType)
                                                  || _nonTransactionalTypermediaTommandHandlersWithResults.ContainsKey(tommandType);

   internal NonTransactionalTommandRegistration? FindNonTransactionalTommandRegistration(Type type) => _nonTransactionalTommands.GetValueOrDefault(type);
   internal bool HasNonTransactionalHandlers => _nonTransactionalTommands.Count > 0;
   internal IReadOnlyCollection<NonTransactionalTommandRegistration> NonTransactionalRegistrations => [.._nonTransactionalTommands.Values.Distinct()];

   internal bool IsTommandHandlingDeferred(Type tommandType) => _nonTransactionalTommands.ContainsKey(tommandType) || _voidTommandHandlers.TryGetValue(tommandType, out var registration) && registration.IsDeferred;

   internal InboxHandlingChoices GetTommandInboxHandling(Type tommandType) =>
      _voidTommandHandlers.TryGetValue(tommandType, out var registration) ? registration.InboxHandling : InboxHandlingChoices.Default;

   internal InboxHandlingChoices GetTeventInboxHandling(Type wrapperTeventType) =>
      InboxHandlingChoices.FromTeventHandlers([.._teventHandlers.Where(it => it.IsMatchingWrapperType(wrapperTeventType)).Select(it => it.InboxHandling)]);

   internal bool HasTommandOrTueryHandler(Type tessageType) => HasTommandHandler(tessageType) || _tueryHandlers.ContainsKey(tessageType);

   internal ISet<TypeId> GetAdvertisedRemoteTessageTypeIds() => _handledRemoteTessageBusTypeIds.Value.Union(_handledRemoteTypermediaTypeIds.Value).ToHashSet();

   internal void AssertContainerSuppliesHandlerDependencies(IDependencyInjectionContainer container)
   {
      if(_allowsMissingDependencies) return;
      IReadOnlyList<string> missingServices = [..GetHandlerDependencies().SelectMany(it => it.DescribeMissingServices(container))];
      State.Assert(missingServices.Count == 0,
                   () => $"These handlers would fail every time they run, because the container can't supply what they depend on:{string.Concat(missingServices.Select(it => $"{Environment.NewLine}- {it}"))}");
   }

   IEnumerable<HandlerDependencies> GetHandlerDependencies() =>
   [
      .._teventHandlers.Select(it => new HandlerDependencies($"The handler of the tevent {it.SubscribedTeventType.FullName}", it.Handler.Dependencies)),
      ..TeventObserverRegistrations.Select(it => new HandlerDependencies($"The observer of the tevent {it.SubscribedTeventType.FullName}", it.Dependencies)),
      .._nonTransactionalTommands.Select(it => TommandHandlerDependencies(it.Key, it.Value.Dependencies)),
      .._voidTommandHandlers.Select(it => TommandHandlerDependencies(it.Key, it.Value.Handler.Dependencies)),
      .._tommandHandlersWithResults.Select(it => TommandHandlerDependencies(it.Key, it.Value.Handler.Dependencies)),
      .._nonTransactionalTypermediaVoidTommandHandlers.Select(it => TommandHandlerDependencies(it.Key, it.Value.Dependencies)),
      .._nonTransactionalTypermediaTommandHandlersWithResults.Select(it => TommandHandlerDependencies(it.Key, it.Value.Handler.Dependencies)),
      .._tueryHandlers.Select(it => new HandlerDependencies($"The handler of the tuery {it.Key.FullName}", it.Value.Dependencies))
   ];

   static HandlerDependencies TommandHandlerDependencies(Type tommandType, IReadOnlyList<Type> dependencies) => new($"The handler of the tommand {tommandType.FullName}", dependencies);

   internal IReadOnlyList<Type> GetRegisteredTypesRequiringExactlyOnceDelivery()
   {
      //Both kinds of subscriptions count. Observed tevent types are advertised too, and an endpoint that observes an exactly-once
      //tevent from another endpoint must receive it exactly once.
      var teventTypes = _subscribedTeventTypes
                       .Where(subscribedType => PublisherTevent.GetWrapperInterfaceType(subscribedType).Is<IPublisherTevent<IExactlyOnceTevent>>());

      var tommandTypes = _voidTommandHandlers.Keys.Where(tommandType => tommandType.Is<IExactlyOnceTommand>());

      return [..tommandTypes.Concat(_nonTransactionalTommands.Keys).Concat(teventTypes)];
   }

   ISet<TypeId> ComputeHandledRemoteTessageBusTypeIds()
   {
      //A tevent subscription is advertised as the wrapper type that matches every wrapper of the subscribed type, because the
      //routing on other endpoints matches wrapped tevents against that type. Only what can be routed is advertised: the routers
      //build tevent routes only from wrappers of remotable tevents. A subscription to any other type is purely local, and is not
      //advertised.
      var handledTeventTypes = _subscribedTeventTypes
                              .Select(PublisherTevent.GetWrapperInterfaceType)
                              .Where(wrapperType => wrapperType.Is<IPublisherTevent<IRemotableTevent>>());

      //The TessageBus delivers exactly-once tommands, and typermedia delivers typermedia tommands. If a remotable tommand is
      //neither, its handler would be advertised, but no route could ever lead to it. That must throw here, because every
      //advertised type must get a route.
      var remotableVoidTommandTypes = _voidTommandHandlers.Keys
                                                          .Where(tommandType => tommandType.Implements<IRemotableTessage>())
                                                          .ToArray();
      var handledTommandTypes = remotableVoidTommandTypes.Where(tommandType => tommandType.Is<IExactlyOnceTommand>()).ToArray();

      var unroutableTommandTypes = remotableVoidTommandTypes.Where(tommandType => !tommandType.Is<IExactlyOnceTommand>() && !tommandType.Is<IAtMostOnceTypermediaTommand>()).ToArray();
      State.Assert(unroutableTommandTypes.Length == 0,
                   $"Handlers that run in a unit of work are registered for these remotable tommand types, but tommands of these types cannot be routed to them: {string.Join(", ", unroutableTommandTypes.Select(it => it.FullName))}. "
                 + $"A remotable tommand with such a handler must be either an exactly-once TessageBus tommand ({nameof(IExactlyOnceTommand)}) or an at-most-once typermedia tommand ({nameof(IAtMostOnceTypermediaTommand)}). "
                 + $"Register the handlers of at-least-once tommands with RegisterNonTransactionalAtLeastOnceTommandHandlers, and those of nontransactional typermedia tommands with RegisterNonTransactionalTypermediaTommandHandlers.");

      var handledTypes = handledTommandTypes.Concat(_nonTransactionalTommands.Keys)
                        .Concat(handledTeventTypes)
                        .ToHashSet();

      _typeMap.AssertMappingsExistFor(handledTypes);

      return handledTypes.Select(_typeMap.GetId)
                         .ToHashSet();
   }

   ISet<TypeId> ComputeHandledRemoteTypermediaTypeIds()
   {
      //bug: A tommand type that implements IRemotableTommand<TResult> but not IRemotableTypermediaTommand<TResult> is advertised here, although no
      //   navigator can post it. ComputeHandledRemoteTessageBusTypeIds rejects the same type without a result. Found by reading, not seen. It does little
      //   harm, since a call to IRemotableTypermediaNavigator.PostAsync with such a tommand does not compile. Rejecting the type here would make endpoints
      //   that can be built today fail, which is a change for the packages' users.
      var handledTypes = _tommandHandlersWithResults.Keys
                                                    .Concat(_tueryHandlers.Keys)
                                                    .Concat(_voidTommandHandlers.Keys.Where(tommandType => tommandType.Is<IAtMostOnceTypermediaTommand>()))
                                                    .Concat(_nonTransactionalTypermediaVoidTommandHandlers.Keys)
                                                    .Concat(_nonTransactionalTypermediaTommandHandlersWithResults.Keys)
                                                    .Where(tessageType => tessageType.Implements<IRemotableTessage>())
                                                    .ToHashSet();

      var remoteResultTypes = _tommandHandlersWithResults.Select(it => (TommandType: it.Key, it.Value.ResultType))
                                                         .Concat(_nonTransactionalTypermediaTommandHandlersWithResults.Select(it => (TommandType: it.Key, it.Value.ResultType)))
                                                         .Where(handler => handler.TommandType.Implements<IRemotableTessage>())
                                                         .Where(handler => handler.ResultType.Implements<IRemotableTessage>())
                                                         .Select(handler => handler.ResultType)
                                                         .ToList();

      var typesNeedingMappings = handledTypes.Concat(remoteResultTypes);

      _typeMap.AssertMappingsExistFor(typesNeedingMappings);

      return handledTypes.Select(_typeMap.GetId)
                         .ToHashSet();
   }

   //A named class and not a bare tuple, because the result type is not only used for handling. The advertisement needs it too:
   //the remotable result of a remotable tommand must have a type-id mapping.
   internal class TommandHandlerWithResult<TContext>(Type resultType, TessageHandlerWithResult<ITommand, TContext, object> handler)
   {
      internal Type ResultType { get; } = resultType;
      internal TessageHandlerWithResult<ITommand, TContext, object> Handler { get; } = handler;
   }
}
