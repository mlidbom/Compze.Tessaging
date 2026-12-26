using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Administration._private;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Internals.Contracts;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading.Tasks;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging.Typermedia;
using Compze.TypeIdentifiers;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.Peers._private;
using Compze.Tessaging.Typermedia._private;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Validation._internal;

namespace Compze.Tessaging.Endpoints;

///<summary>Configures an endpoint while it is being built. Passed to <see cref="IEndpointEnvironment.Configure"/><br/>
/// and to the <c>Declare</c> method of an endpoint declaration.</summary>
///<remarks>Its methods throw an <see cref="InvalidOperationException"/> once the endpoint has been built. It is an<br/>
/// <see cref="ILocalTessagingEngineBuilder"/>, so a method that takes one can register the same handlers for an<br/>
/// endpoint and for a container without endpoints.</remarks>
public abstract class EndpointBuilder : ILocalTessagingEngineBuilder
{
   readonly IContainerBuilder _containerBuilder;
   readonly LocalTessagingEngineBuilder _engine = new();

   readonly List<IEndpointAddressAnnouncer> _addressAnnouncers = [];
   readonly List<EndpointId> _requiredPeers = [];

   private protected IReadOnlySet<EndpointId> RequiredPeerIds => _requiredPeers.ToHashSet();

   readonly BestEffortSubscriptionDeclarations _subscriptionDeclarations;

   ///<summary>Registers handlers that run when best-effort delivery from another endpoint starts, or resumes after<br/>
   /// tevents may have been lost.</summary>
   public IBestEffortSubscriptionNotifications BestEffortSubscriptionNotifications => _subscriptionDeclarations;

   readonly List<EndpointId> _unqueuedPeers = [];

   private protected IReadOnlySet<EndpointId> UnqueuedPeerIds => _unqueuedPeers.ToHashSet();

   readonly AdministrationSettings _administration = new();
   readonly List<AdministrationTeventObserver> _administrationTeventObservers = [];
   HandlerAvailabilityTimeout _handlerAvailabilityTimeout = Compze.Tessaging._private.HandlerAvailability.HandlerAvailabilityTimeout.Default;
   bool _handlerAvailabilityTimeoutDeclared;
   Action<IComponentRegistrar>? _registerTransportProtocol;
   ITessagesInFlightTracker? _tessagesInFlightTracker;
   bool _isComposed;

   private protected EndpointBuilder(IContainerBuilder containerBuilder, EndpointConfiguration configuration)
   {
      _subscriptionDeclarations = new(AssertCompositionOpen);
      _containerBuilder = containerBuilder;
      Configuration = configuration;
   }

   ///<summary>Registers components in the endpoint's container.</summary>
   public IComponentRegistrar Registrar => _containerBuilder.Registrar;

   ///<summary>Registers components in the endpoint's container, and the type mappings the endpoint needs, with<br/>
   /// <c>registrar.RequireMappedTypesFromAssemblyContaining&lt;T&gt;()</c>.</summary>
   public EndpointBuilder RegisterComponents(Action<IComponentRegistrar> register)
   {
      AssertCompositionOpen();
      register(Registrar);
      return this;
   }

   ///<summary>The identity of the endpoint.</summary>
   public EndpointConfiguration Configuration { get; }

   ///<summary>Registers handlers of tevents and exactly-once tommands.</summary>
   public EndpointBuilder RegisterTessageBusHandlers(Action<ITessageBusHandlerRegistrar> register)
   {
      AssertCompositionOpen();
      _engine.RegisterTessageBusHandlers(register);
      return this;
   }

   ///<summary>Registers handlers of tueries and typermedia tommands.</summary>
   public EndpointBuilder RegisterTypermediaHandlers(Action<ITypermediaHandlerRegistrar> register)
   {
      AssertCompositionOpen();
      _engine.RegisterTypermediaHandlers(register);
      return this;
   }

   ///<summary>Registers observers of committed tevents, which run outside any transaction. See<br/>
   /// <see cref="ITeventObservationRegistrar"/>.</summary>
   public EndpointBuilder ObserveTevents(Action<ITeventObservationRegistrar> registerObservations)
   {
      AssertCompositionOpen();
      _engine.ObserveTevents(registerObservations);
      return this;
   }

   ILocalTessagingEngineBuilder ILocalTessagingEngineBuilder.RegisterTessageBusHandlers(Action<ITessageBusHandlerRegistrar> register) => RegisterTessageBusHandlers(register);
   ILocalTessagingEngineBuilder ILocalTessagingEngineBuilder.RegisterTypermediaHandlers(Action<ITypermediaHandlerRegistrar> register) => RegisterTypermediaHandlers(register);
   ILocalTessagingEngineBuilder ILocalTessagingEngineBuilder.ObserveTevents(Action<ITeventObservationRegistrar> observe) => ObserveTevents(observe);

   ///<summary>Registers observers of the tevents that the endpoint publishes about itself, such as a failed<br/>
   /// handling attempt. See <see cref="IAdministrationTeventObservationRegistrar"/>. Unlike the tevents of<br/>
   /// <see cref="ObserveTevents"/>, these can report a unit of work that rolled back.</summary>
   public EndpointBuilder ObserveAdministrationTevents(Action<IAdministrationTeventObservationRegistrar> observe)
   {
      AssertCompositionOpen();
      observe(new AdministrationTeventObservationRegistrar(observer =>
      {
         AssertCompositionOpen();
         _administrationTeventObservers.Add(observer);
      }));
      return this;
   }

   ///<summary>Subscribes the endpoint to tevents compatible with <typeparamref name="TTevent"/>, so that dynamic<br/>
   /// observers can observe them. See <see cref="IDynamicTeventObservers"/>. It registers no observer itself.</summary>
   ///<remarks>
   /// <para>An endpoint subscribes to other endpoints' tevents only when it starts. So in an endpoint, creating<br/>
   /// a dynamic observer throws unless its tevent type is compatible with a type subscribed to here, even if only<br/>
   /// this endpoint publishes it. A tevent that arrives while no dynamic observer observes it is not queued for<br/>
   /// later ones.</para>
   /// <para>If <typeparamref name="TTevent"/> is not remotable, such as <see cref="ITevent"/>, this does not<br/>
   /// subscribe the endpoint to other endpoints' tevents. Dynamic observers of remotable types can then be created<br/>
   /// too, but get other endpoints' tevents only if those arrive because of another subscription.</para>
   ///</remarks>
   public EndpointBuilder SubscribeForDynamicObservers<TTevent>() where TTevent : ITevent
   {
      AssertCompositionOpen();
      TessageInspector.AssertValidForSubscription<TTevent>();
      _engine.HandlerRegistrations.SubscribeForDynamicObservers(typeof(TTevent));
      return this;
   }

   //todo: This just taking an IComponentRegistrar feels iffy. Can we make setting up the protocol easier and safer to do?
   ///<summary>Configures the endpoint's transport. Usually called through <c>NamedPipeEndpointTransport()</c> or<br/>
   /// <c>TcpEndpointTransport(listenAddress)</c>. Must be called exactly once.</summary>
   public EndpointBuilder ConfigureTransport(Action<IComponentRegistrar> registerTransport)
   {
      AssertCompositionOpen();
      State.Assert(_registerTransportProtocol is null, () => "The endpoint already declared its transport protocol — an endpoint speaks exactly one.");
      _registerTransportProtocol = registerTransport;
      return this;
   }

   ///<summary>Sets the registry through which the endpoint discovers other endpoints. An endpoint can have only<br/>
   /// one. Without a registry, it connects to no other endpoint, but still serves those that connect to it.</summary>
   public EndpointBuilder DiscoverEndpointsThrough(IEndpointRegistry registry)
   {
      AssertCompositionOpen();
      if(ReferenceEquals(EndpointRegistry, registry)) return this; //Idempotent: ParticipateIn and a direct declaration may both name the endpoint's one registry.
      State.Assert(EndpointRegistry is null, () => $"The endpoint already declared the registry it discovers endpoints through — an endpoint discovers through exactly one {nameof(IEndpointRegistry)}.");
      EndpointRegistry = registry;
      return this;
   }

   ///<summary>Announces the endpoint's address to <paramref name="announcer"/>, so that others can discover the<br/>
   /// endpoint. Can be called for several announcers. The address is announced once the endpoint listens at it,<br/>
   /// and retracted when the endpoint begins to stop.</summary>
   public EndpointBuilder AnnounceAddressTo(IEndpointAddressAnnouncer announcer)
   {
      AssertCompositionOpen();
      if(!_addressAnnouncers.Contains(announcer)) _addressAnnouncers.Add(announcer); //Idempotent for the same announcer: ParticipateIn and a direct declaration may both name it.
      return this;
   }

   ///<summary>Both discovers other endpoints through <paramref name="registry"/> and announces this endpoint in<br/>
   /// it. The same as calling <see cref="DiscoverEndpointsThrough"/> and <see cref="AnnounceAddressTo"/>.</summary>
   public EndpointBuilder ParticipateIn<TRegistry>(TRegistry registry) where TRegistry : IEndpointRegistry, IEndpointAddressAnnouncer
   {
      DiscoverEndpointsThrough(registry);
      AnnounceAddressTo(registry);
      return this;
   }

   ///<summary>Declares endpoints that must not miss tevents because this endpoint has not discovered them yet.<br/>
   /// Each time this endpoint starts, it holds every remotable tevent it publishes for each required endpoint<br/>
   /// until it has discovered that endpoint. It then delivers, in order, those that the required endpoint<br/>
   /// subscribes to, and drops the rest. Publishing never waits for a required endpoint.</summary>
   ///<remarks>
   /// <para>An <see cref="IExactlyOnceTevent"/> is held in the outbox. It stays there when this endpoint restarts,<br/>
   /// and there is no limit to how many are held. Other tevents are held in memory. They are lost when the process<br/>
   /// ends, and publishing throws a <see cref="TessageBus.Exceptions.BestEffortTeventQueueOverflowException"/><br/>
   /// when 10,000 are held for one endpoint.</para>
   /// <para>From the discovery until this endpoint restarts, the required endpoint is treated as any other.</para>
   /// <para>An exactly-once endpoint can declare the same endpoint here and with<br/>
   /// <see cref="DoNotQueueTeventsFor"/>. Then only exactly-once tevents are held for it. Building a best-effort<br/>
   /// endpoint that does so throws.</para>
   ///</remarks>
   public EndpointBuilder RequirePeers(params EndpointId[] requiredPeers)
   {
      AssertCompositionOpen();
      State.Assert(!requiredPeers.Contains(Configuration.Id), () => "An endpoint cannot require itself: a peer is another endpoint, and the endpoint's own handler map serves its tessages in-boundary.");
      _requiredPeers.AddRange(requiredPeers);
      return this;
   }

   ///<summary>Declares endpoints for which best-effort tevents are not queued while they are disconnected. A<br/>
   /// tevent published while such an endpoint is disconnected is dropped for that endpoint. When a delivery to it<br/>
   /// fails, the tevents queued for it are dropped too.</summary>
   ///<remarks>It does not affect <see cref="IExactlyOnceTevent"/>s, which wait in the outbox for an endpoint that<br/>
   /// is disconnected. See <see cref="RequirePeers"/> for declaring an endpoint in both.</remarks>
   public EndpointBuilder DoNotQueueTeventsFor(params EndpointId[] peers)
   {
      AssertCompositionOpen();
      State.Assert(!peers.Contains(Configuration.Id), () => "An endpoint cannot decline queueing for itself: a peer is another endpoint, and the endpoint's own handler map serves its tessages in-boundary.");
      _unqueuedPeers.AddRange(peers);
      return this;
   }

   ///<summary>Sets how long a send waits when no handler of the tuery or tommand can be reached, or several<br/>
   /// endpoints handle its type, before it throws. The default is 30 seconds. Can be called only once.</summary>
   public EndpointBuilder SetHandlerAvailabilityTimeout(TimeSpan timeout)
   {
      AssertCompositionOpen();
      State.Assert(!_handlerAvailabilityTimeoutDeclared, () => "The endpoint already declared its handler-availability timeout — an endpoint has exactly one.");
      _handlerAvailabilityTimeoutDeclared = true;
      _handlerAvailabilityTimeout = new HandlerAvailabilityTimeout(timeout);
      return this;
   }

   internal void SetAdministrationTeventQueueCapacity(int capacity)
   {
      AssertCompositionOpen();
      Argument.Assert(capacity > 0);
      _administration.TeventQueueCapacity = capacity;
   }

   internal EndpointBuilder UseTessagesInFlightTracker(ITessagesInFlightTracker tracker)
   {
      AssertCompositionOpen();
      _tessagesInFlightTracker = tracker;
      return this;
   }

   private protected void AssertCompositionOpen() =>
      State.Assert(!_isComposed, () => "The endpoint is already built — its EndpointBuilder exists only inside the declaration's build, and the build closes the handler map.");

   private protected virtual void AssertConfigurationComplete()
   {
      State.Assert(_registerTransportProtocol is not null,
                   () => "The endpoint declares no transport protocol. Declare it in the environment — endpointBuilder.NamedPipeEndpointTransport() or endpointBuilder.TcpEndpointTransport(listenAddress).");
   }

   void RegisterSharedEndpointCore()
   {
      Registrar.Register(Singleton.For<EndpointId>().Instance(Configuration.Id),
                         Singleton.For<EndpointConfiguration>().Instance(Configuration),
                         Singleton.For<EndpointInstance>().CreatedBy((EndpointConfiguration configuration) => EndpointInstance.Create(configuration.Id)),
                         Singleton.For<AdministrationSettings>().Instance(_administration),
                         Singleton.For<InboxClock>().CreatedBy((TimeProvider clock) => new InboxClock(clock)),
                         Singleton.For<HandlerAvailabilityTimeout>().Instance(_handlerAvailabilityTimeout),
                         Singleton.For<ConnectionLog>().Instance(ConnectionLog.ForEndpoint));

      EndpointInformationQueryExecutor.RegisterWith(Registrar);

      _registerTransportProtocol!(Registrar);
      TessagingSerializer.RegisterWith(Registrar);
      TypermediaSerializer.RegisterWith(Registrar);

      //The engine and its application-facing interfaces — the same core a plain container's LocalTessagingEngine composes.
      Registrar.RegisterLocalTessagingEngineCore(_engine.HandlerRegistrations, _tessagesInFlightTracker ?? new NullOpTessagesInFlightTracker())
               .Register(Singleton.For<TessageHandlerMap>().CreatedBy((TessageHandlerRegistrations registrations, ITypeMap typeMap) => registrations.BuildHandlerMap(typeMap)))
               .UnitOfWorkTeventPublisher()
               .IndependentTeventPublisher()
               .LocalTypermediaNavigatorSession()
               .IndependentLocalTypermediaNavigator();

      //The transport-speaking substrate: one router, the known peers and their public read view, the waiting sends' availability
      //machinery, the best-effort tevent delivery leg (the RequirePeers/DoNotQueueTeventsFor declarations are captured by the
      //lists), and the tier's request handling.
      Registrar.PeerRegistry()
               .KnownPeers()
               .TessagingTransport()
               .HandlerAvailability()
               .BestEffortTeventDelivery(_requiredPeers, _unqueuedPeers, _subscriptionDeclarations)
               .TessagingTransportMessagePoster()
               .BestEffortTessagingRequestHandlers();

      //Typermedia's serving and navigating sides ride the same substrate: typermedia tessages route through the endpoint's
      //one router, and the one advertisement carries the typermedia types beside the TessageBus ones.
      TypermediaHandlerExecutor.RegisterWith(Registrar);
      Registrar.TypermediaTransportServer()
               .TypermediaTransport()
               .TypermediaRouting()
               .RemotableTypermediaNavigator();

      //The endpoint's administration, over the inbox administration the tier registered.
      Registrar.TessagingAdministration([.._administrationTeventObservers]);
   }

   private protected TBuiltEndpoint BuildEndpoint<TBuiltEndpoint>(Func<IDependencyInjectionContainer, TBuiltEndpoint> createEndpoint) where TBuiltEndpoint : Endpoint
   {
      AssertConfigurationComplete();
      //The tier registers first: the shared substrate adapts to what the tier declares - the peer registry's durability
      //follows the tier's declared persistence, so the sql layers must already be registered when it registers.
      RegisterTierComponents();
      RegisterSharedEndpointCore();
      _isComposed = true;

      var container = _containerBuilder.Build();
      try
      {
         return CreateConfiguredEndpoint(container, createEndpoint);
      }
      catch
      {
         //todo: A retry can encounter resources a consumer's component still holds while this cleanup finishes.
         //   The endpoint itself takes its process lock only at startup.
         _ = DisposeAfterFailedBuildAsync(container);
         throw;
      }
   }

   static async Task DisposeAfterFailedBuildAsync(IDependencyInjectionContainer container)
   {
      var reporter = container.RootResolver.Resolve<IBackgroundExceptionReporter>();
      var cleanup = StopEngineAndDisposeContainerAsync(container);
      await cleanup.caf(ConfigureAwaitOptions.SuppressThrowing);
      if(cleanup.Exception is {} failure) reporter.ReportException(failure.InnerExceptions.Single());
      if(cleanup.IsCanceled) reporter.ReportException(new TaskCanceledException(cleanup));
   }

   static async Task StopEngineAndDisposeContainerAsync(IDependencyInjectionContainer container)
   {
      if(container.RootResolver.Resolve<ContainerEngineAccessor>().EngineOrNull is {} engine)
         await engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.Disposal, CancellationToken.None).caf(ConfigureAwaitOptions.SuppressThrowing);
      await container.DisposeAsync().caf();
   }

   TBuiltEndpoint CreateConfiguredEndpoint<TBuiltEndpoint>(IDependencyInjectionContainer container, Func<IDependencyInjectionContainer, TBuiltEndpoint> createEndpoint) where TBuiltEndpoint : Endpoint
   {
      //Compose the type map here, at composition, so a missing or contradicting type-mapping requirement fails while the
      //composition is still on the stack rather than when the endpoint first serializes something.
      container.RootResolver.Resolve<ITypeMap>();
      var handlerMap = container.RootResolver.Resolve<TessageHandlerMap>();
      handlerMap.AssertContainerSuppliesHandlerDependencies(container);
      //The discovery response includes the endpoint identity and the advertisement from its handler map.
      var advertised = ValidateHandlerMapAndGetAdvertisedTypeIds(handlerMap);
      var discovery = container.RootResolver.Resolve<EndpointInformationQueryExecutor>();
      var handlers = container.RootResolver.Resolve<SubscriptionNotificationHandlers>();
      var advertisement = new EndpointInformation(Configuration.Name, Configuration.Id,
         [..advertised.Select(it => it.CanonicalString)],
         new SubscriptionNotificationSupport(container.RootResolver.Resolve<EndpointInstance>().Id, [..handlers.Publishers]));
      discovery.RegisterQueryHandler<EndpointInformationQuery, EndpointInformation>((_, _, _) => advertisement);
      var deliveringPublisherInstances = container.RootResolver.Resolve<DeliveringPublisherInstances>();
      //A start notice always arrives from another endpoint, over the wire.
      discovery.RegisterQueryHandler<DeliveryStartedOrResumedNotice, SubscriptionAcknowledgement>((notice, _, sender) => deliveringPublisherInstances.Accept(notice, sender._assert().NotNull()));
      discovery.RegisterQueryHandler<SubscriberConfirmationRequest, SubscriptionAcknowledgement>((request, scope, _) => scope.Resolve<BestEffortAttachments>().Confirm(request));

      return createEndpoint(container);
   }

   private protected virtual void RegisterTierComponents() {}

   private protected virtual ISet<TypeId> ValidateHandlerMapAndGetAdvertisedTypeIds(TessageHandlerMap handlerMap) => handlerMap.GetAdvertisedRemoteTessageTypeIds();

   private protected TessageHandlerRegistrations HandlerRegistrations => _engine.HandlerRegistrations;

   private protected IReadOnlyList<IEndpointAddressAnnouncer> AddressAnnouncers => _addressAnnouncers;
   private protected IEndpointRegistry? EndpointRegistry { get; private set; }
}
