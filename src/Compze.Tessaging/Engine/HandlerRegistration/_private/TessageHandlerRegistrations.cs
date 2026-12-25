using Compze.Tessaging.Engine._private;
using Compze.Tessaging.Validation._internal;
using Compze.Internals.Contracts;
using Compze.Tessaging.TessageBus._private.AtLeastOnce;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Threading;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

sealed class TessageHandlerRegistrations
{
   readonly IMonitor _monitor = IMonitor.New();
   bool _isHandlerMapBuilt;
   bool _allowsMissingDependencies;

   readonly List<TeventHandlerRegistration> _teventHandlers = [];
   readonly List<TeventObserverRegistration> _teventObservers = [];
   readonly Dictionary<Type, NonTransactionalTommandRegistration> _nonTransactionalTommands = [];
   readonly Dictionary<Type, VoidTommandHandlerRegistration> _voidTommandHandlers = new();
   readonly Dictionary<Type, TessageHandlerMap.TommandHandlerWithResult<IUnitOfWorkResolver>> _tommandHandlersWithResults = new();
   readonly Dictionary<Type, TessageHandler<ITommand, IScopeResolver>> _nonTransactionalTypermediaVoidTommandHandlers = new();
   readonly Dictionary<Type, TessageHandlerMap.TommandHandlerWithResult<IScopeResolver>> _nonTransactionalTypermediaTommandHandlersWithResults = new();
   readonly Dictionary<Type, TessageHandlerWithResult<ITuery, IScopeResolver, object>> _tueryHandlers = new();
   readonly List<Type> _subscribedTeventTypes = [];
   readonly List<Type> _dynamicObserverSubscriptionTypes = [];

   internal void AddTeventHandler<TTevent>(TessageHandler<TTevent, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTevent : ITevent => _monitor.Locked(() =>
   {
      AssertRegistrationOpen();
      _teventHandlers.Add(TeventHandlerRegistration.Create(handler, InboxHandlingChoices.Create(order, transactionTimeout)));
      _subscribedTeventTypes.Add(typeof(TTevent));
   });

   internal void AddTeventObserver(TeventObserverRegistration observer) => _monitor.Locked(() =>
   {
      AssertRegistrationOpen();
      _teventObservers.Add(observer);
      _subscribedTeventTypes.Add(observer.SubscribedTeventType);
   });

   internal void SubscribeForDynamicObservers(Type teventType) => _monitor.Locked(() =>
   {
      AssertRegistrationOpen();
      _dynamicObserverSubscriptionTypes.Add(teventType);
      _subscribedTeventTypes.Add(teventType);
   });

   internal void AddVoidTommandHandler<TTommand>(TessageHandler<TTommand, IUnitOfWorkResolver> handler, HandlingOrder order = HandlingOrder.Ordered, TimeSpan? transactionTimeout = null) where TTommand : ITommand =>
      _monitor.Locked(() => RegisterVoidTommandHandler(handler, isDeferred: false, InboxHandlingChoices.Create(order, transactionTimeout)));

   internal void AddDeferredTommandHandler<TTommand>(TessageHandler<TTommand, IUnitOfWorkResolver> handler, HandlingOrder order, TimeSpan? transactionTimeout) where TTommand : IExactlyOnceTommand =>
      _monitor.Locked(() => RegisterVoidTommandHandler(handler, isDeferred: true, InboxHandlingChoices.Create(order, transactionTimeout)));

   internal void AddNonTransactionalTommandHandler<TTommand>(NonTransactionalTommandRegistration handler) where TTommand : IAtLeastOnceTommand =>
      _monitor.Locked(() =>
      {
         AssertRegistrationOpen();
         TessageInspector.AssertValid<TTommand>();
         AssertSingleHandlerKindIsUnregistered(_voidTommandHandlers, typeof(TTommand));
         AssertSingleHandlerKindIsUnregistered(_nonTransactionalTommands, typeof(TTommand));
         _nonTransactionalTommands.Add(typeof(TTommand), handler);
      });

   void RegisterVoidTommandHandler<TTommand>(TessageHandler<TTommand, IUnitOfWorkResolver> handler, bool isDeferred, InboxHandlingChoices inboxHandling) where TTommand : ITommand
   {
      AssertRegistrationOpen();
      TessageInspector.AssertValid<TTommand>();
      State.Assert(!typeof(TTommand).Implements(typeof(ITommand<>)),
                   $"{typeof(TTommand)} expects a result. You must register a handler that returns its result.");
      AssertSingleHandlerKindIsUnregistered(_voidTommandHandlers, typeof(TTommand));

      AssertSingleHandlerKindIsUnregistered(_nonTransactionalTommands, typeof(TTommand));
      _voidTommandHandlers.Add(typeof(TTommand),
                               new VoidTommandHandlerRegistration(handler.Adapt<ITommand>(tommand => (TTommand)tommand), isDeferred, inboxHandling));
   }

   internal void AddTommandHandlerWithResult<TTommand, TResult>(TessageHandlerWithResult<TTommand, IUnitOfWorkResolver, TResult> handler) where TTommand : ITommand<TResult> where TResult : class => _monitor.Locked(() =>
   {
      AssertRegistrationOpen();
      TessageInspector.AssertValid<TTommand>();
      AssertSingleHandlerKindIsUnregistered(_tommandHandlersWithResults, typeof(TTommand));

      _tommandHandlersWithResults.Add(typeof(TTommand),
                                      new TessageHandlerMap.TommandHandlerWithResult<IUnitOfWorkResolver>(typeof(TResult), handler.Adapt<ITommand, object>(tommand => (TTommand)tommand, (tommand, result) => TessageValidator.RequireResult(tommand, result))));
   });

   internal void AddNonTransactionalTypermediaVoidTommandHandler<TTommand>(TessageHandler<TTommand, IScopeResolver> handler) where TTommand : INonTransactionalTypermediaTommand => _monitor.Locked(() =>
   {
      AssertRegistrationOpen();
      TessageInspector.AssertValid<TTommand>();
      AssertNonTransactionalHandlingAllowed<TTommand>();
      State.Assert(!typeof(TTommand).Implements(typeof(ITommand<>)),
                   $"{typeof(TTommand)} expects a result. You must register a handler that returns its result.");
      AssertSingleHandlerKindIsUnregistered(_nonTransactionalTypermediaVoidTommandHandlers, typeof(TTommand));

      _nonTransactionalTypermediaVoidTommandHandlers.Add(typeof(TTommand), handler.Adapt<ITommand>(tommand => (TTommand)tommand));
   });

   internal void AddNonTransactionalTypermediaTommandHandlerWithResult<TTommand, TResult>(TessageHandlerWithResult<TTommand, IScopeResolver, TResult> handler) where TTommand : INonTransactionalTypermediaTommand<TResult> where TResult : class => _monitor.Locked(() =>
   {
      AssertRegistrationOpen();
      TessageInspector.AssertValid<TTommand>();
      AssertNonTransactionalHandlingAllowed<TTommand>();
      AssertSingleHandlerKindIsUnregistered(_nonTransactionalTypermediaTommandHandlersWithResults, typeof(TTommand));

      _nonTransactionalTypermediaTommandHandlersWithResults.Add(typeof(TTommand),
                                                                new TessageHandlerMap.TommandHandlerWithResult<IScopeResolver>(typeof(TResult), handler.Adapt<ITommand, object>(tommand => (TTommand)tommand, (tommand, result) => TessageValidator.RequireResult(tommand, result))));
   });

   static void AssertNonTransactionalHandlingAllowed<TTommand>() =>
      State.Assert(!typeof(TTommand).Is<IMustBeHandledTransactionally>(),
                   $"{typeof(TTommand).FullName} must be handled transactionally ({nameof(IMustBeHandledTransactionally)}), so a handler that runs outside any unit of work can't serve it.");

   internal void AddTueryHandler<TTuery, TResult>(TessageHandlerWithResult<TTuery, IScopeResolver, TResult> handler) where TTuery : ITuery<TResult> where TResult : class => _monitor.Locked(() =>
   {
      AssertRegistrationOpen();
      TessageInspector.AssertValid<TTuery>();
      AssertSingleHandlerKindIsUnregistered(_tueryHandlers, typeof(TTuery));

      _tueryHandlers.Add(typeof(TTuery), handler.Adapt<ITuery, object>(tuery => (TTuery)tuery, (tuery, result) => TessageValidator.RequireResult(tuery, result)));
   });

   internal void AllowMissingDependencies() => _monitor.Locked(() =>
   {
      AssertRegistrationOpen();
      _allowsMissingDependencies = true;
   });

   internal TessageHandlerMap BuildHandlerMap(ITypeMap typeMap) => _monitor.Locked(() =>
   {
      _isHandlerMapBuilt = true;
      return new TessageHandlerMap(teventHandlers: [.._teventHandlers],
                                      teventObservers: [.._teventObservers],
                                      dynamicObserverSubscriptionTypes: [.._dynamicObserverSubscriptionTypes],
                                      nonTransactionalTommands: new Dictionary<Type, NonTransactionalTommandRegistration>(_nonTransactionalTommands),
                                      voidTommandHandlers: new Dictionary<Type, VoidTommandHandlerRegistration>(_voidTommandHandlers),
                                      tommandHandlersWithResults: new Dictionary<Type, TessageHandlerMap.TommandHandlerWithResult<IUnitOfWorkResolver>>(_tommandHandlersWithResults),
                                      nonTransactionalTypermediaVoidTommandHandlers: new Dictionary<Type, TessageHandler<ITommand, IScopeResolver>>(_nonTransactionalTypermediaVoidTommandHandlers),
                                      nonTransactionalTypermediaTommandHandlersWithResults: new Dictionary<Type, TessageHandlerMap.TommandHandlerWithResult<IScopeResolver>>(_nonTransactionalTypermediaTommandHandlersWithResults),
                                      tueryHandlers: new Dictionary<Type, TessageHandlerWithResult<ITuery, IScopeResolver, object>>(_tueryHandlers),
                                      subscribedTeventTypes: [.._subscribedTeventTypes],
                                      allowsMissingDependencies: _allowsMissingDependencies,
                                      typeMap: typeMap);
   });

   void AssertRegistrationOpen() =>
      State.Assert(!_isHandlerMapBuilt,
                   () => $"The {nameof(TessageHandlerMap)} is already built. Register all handlers before building the container.");

   static void AssertSingleHandlerKindIsUnregistered<THandler>(Dictionary<Type, THandler> handlers, Type tessageType) =>
      State.Assert(!handlers.ContainsKey(tessageType),
                   $"A handler for {tessageType.FullName} is already registered. Tueries and tommands are single-handler tessages. The handler map allows only one registration per type.");
}
