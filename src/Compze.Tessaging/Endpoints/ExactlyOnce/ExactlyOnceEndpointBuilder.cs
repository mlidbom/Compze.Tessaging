using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.EndpointCatalog;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging.TessageBus._private.RemovedTypes;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._private.SqlLayer;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.TessageBus._private.AtLeastOnce;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageTypes;
using Compze.Threading;

namespace Compze.Tessaging.Endpoints.ExactlyOnce;

///<summary>Configures an <see cref="ExactlyOnceEndpoint"/> while it is being built. See<br/>
/// <see cref="EndpointBuilder"/>.</summary>
public sealed class ExactlyOnceEndpointBuilder : EndpointBuilder
{
   Action<IComponentRegistrar>? _registerDomainDatabase;
   ExactlyOnce.RetryPolicy? _retryPolicy;
   DirectoryInfo? _tommandRunnerLockFolder;
   DirectoryInfo? _testTommandRunnerLockFolder;
   WaitTimeout? _handoverTimeout;
   Func<IAtLeastOnceTessage, OrderingPartitionId?>? _partitioner;
   readonly List<Func<IRootResolver, CancellationToken, Task>> _claimCallbacks = [];
   readonly List<Func<IRootResolver, CancellationToken, Task>> _handoverRequestCallbacks = [];

   internal void StoreTestTommandRunnerLocksIn(DirectoryInfo folder)
   {
      AssertCompositionOpen();
      _testTommandRunnerLockFolder = folder;
   }

   internal ExactlyOnceEndpointBuilder(IContainerBuilder containerBuilder, EndpointConfiguration configuration) : base(containerBuilder, configuration) {}

   ///<summary>Sets how long the endpoint retries a tessage whose handling fails, before it marks the tessage<br/>
   /// failed. The default is 5 minutes. Can be called only once.</summary>
   public ExactlyOnceEndpointBuilder UseRetryPolicy(RetryPolicy policy)
   {
      AssertCompositionOpen();
      State.Assert(_retryPolicy is null, () => "The endpoint already declared its retry policy — an endpoint has exactly one.");
      _retryPolicy = policy;
      return this;
   }

   ///<summary>Divides the endpoint's ordered tessages into partitions. The tessages of one partition are handled<br/>
   /// one at a time, in the order the endpoint received them. Different partitions are handled at the same time,<br/>
   /// up to 20 tessages at once. Can be called only once. Without a partitioner, the endpoint handles all ordered<br/>
   /// tessages one at a time (<see cref="HandlingOrder.Ordered"/>).</summary>
   ///<remarks>
   /// <para>A tessage that keeps failing blocks only its own partition. Access to memory that handlers of<br/>
   /// different partitions share must be synchronized.</para>
   /// <para>A tessage for which <paramref name="partitioner"/> returns null is ordered among all the others: it is<br/>
   /// handled alone, after every ordered tessage received before it, and before every one received after it.</para>
   /// <para><paramref name="partitioner"/> is not called for a tessage whose handlers are all<br/>
   /// <see cref="HandlingOrder.Unordered"/>. It is called for a tommand of a nontransactional handler<br/>
   /// (<see cref="RegisterNonTransactionalAtLeastOnceTommandHandlers"/>). For such a tommand, null means that it<br/>
   /// is unordered. In a partition, it blocks the tessages behind it until it is handled or marked failed, also<br/>
   /// while it waits to be retried.</para>
   ///</remarks>
   ///<param name="partitioner">Returns the partition of a tessage: a tommand, or a tevent without its<br/>
   /// <see cref="IPublisherTevent{TTevent}"/> wrapper. It must use only the tessage, and return the same result<br/>
   /// for it for as long as the process runs. If it throws, the endpoint stops on a fatal failure. It is not<br/>
   /// called for a tessage that the endpoint cannot deserialize, which is ordered as if it had returned null.</param>
   public ExactlyOnceEndpointBuilder PartitionHandlingOrderBy(Func<IAtLeastOnceTessage, OrderingPartitionId?> partitioner)
   {
      AssertCompositionOpen();
      State.Assert(_partitioner is null, () => "The endpoint already declared its ordering partitioner: an endpoint has one, which is called for every tessage.");
      _partitioner = partitioner;
      return this;
   }

   ///<summary>Sets the folder of the lock files that ensure that only one process at a time runs the endpoint's<br/>
   /// nontransactional tommand handlers. Can be called only once. The default is <c>Compze/TommandRunners</c> in<br/>
   /// the local application data folder of the account that runs the process.</summary>
   ///<remarks>
   /// <para>Every process on the machine that may run the endpoint with the same database must use the same<br/>
   /// folder. A process with another folder cannot start the endpoint until the previous process has stopped it<br/>
   /// normally.</para>
   /// <para>The folder must survive restarts, and nothing may delete files from it. If it is lost after a process<br/>
   /// has crashed, the endpoint cannot start until an administrator has repaired its database. So set it if the<br/>
   /// default folder is not on persistent storage, such as in a container.</para>
   ///</remarks>
   public ExactlyOnceEndpointBuilder StoreTommandRunnerLocksIn(DirectoryInfo folder)
   {
      AssertCompositionOpen();
      State.Assert(_tommandRunnerLockFolder is null, () => "The endpoint already declared the folder of its tommand runner locks: an endpoint stores them in one.");
      _tommandRunnerLockFolder = folder;
      return this;
   }

   ///<summary>Registers deferred tommand handlers. A deferred handler runs in its own unit of work after the<br/>
   /// sender's has committed, also when this endpoint sent the tommand.</summary>
   public ExactlyOnceEndpointBuilder RegisterDeferredTessageBusHandlers(Action<IDeferredTommandHandlerRegistrar> register)
   {
      AssertCompositionOpen();
      HandlerRegistrar.RunCallback<DeferredTessageBusHandlerRegistrar>(new(HandlerRegistrations), register);
      return this;
   }

   ///<summary>Registers tommand handlers that run outside any transaction, for work outside the database, such as<br/>
   /// running a program. The tessages that a handler returns are published and sent in the same transaction that<br/>
   /// completes the tommand.</summary>
   public ExactlyOnceEndpointBuilder RegisterNonTransactionalAtLeastOnceTommandHandlers(Action<INonTransactionalAtLeastOnceTommandHandlerRegistrar> register)
   {
      AssertCompositionOpen();
      HandlerRegistrar.RunCallback<NonTransactionalTommandHandlerRegistrar>(new(HandlerRegistrations), register);
      return this;
   }

   ///<summary>Lets a new process take over the endpoint from the process that runs it, such as when a new version<br/>
   /// of the application replaces the running one. Can be called only once. When the new process starts the<br/>
   /// endpoint, the running process runs the work declared with <see cref="OnHandoverRequested"/>, stops the<br/>
   /// endpoint as <see cref="IEndpoint.StopAsync"/> does, disposes its container, and completes<br/>
   /// <see cref="IEndpoint.Stopped"/>. The start in the new process then goes on.</summary>
   ///<remarks>
   /// <para>Both processes must declare it. Without it, a process cannot request the endpoint, and does not<br/>
   /// respond to a request. The processes communicate through the domain database, so they can run on different<br/>
   /// machines.</para>
   /// <para>Until the new process has announced the endpoint, or <paramref name="timeout"/> has passed,<br/>
   /// <c>InterprocessEndpointRegistry.GetAddressAsync</c> waits for it, as after<br/>
   /// <see cref="IEndpoint.HandOverToSuccessorAsync"/>.</para>
   /// <para>The container is disposed on a thread-pool thread. Do not use this if its components must be disposed<br/>
   /// on a specific thread, such as a UI thread.</para>
   ///</remarks>
   ///<param name="timeout">How long the start in the new process waits for the endpoint. Then it throws an<br/>
   /// <see cref="Exceptions.EndpointAlreadyRunningInAnotherProcessException"/>. Must be positive and finite. It<br/>
   /// must cover the whole handover: the work declared with <see cref="OnHandoverRequested"/>, up to 30 seconds<br/>
   /// for the stop, and up to two minutes for disposing the container. If another process has already requested<br/>
   /// the endpoint, it also covers the wait for that request to end.</param>
   public ExactlyOnceEndpointBuilder EnableProcessHandover(WaitTimeout timeout)
   {
      AssertCompositionOpen();
      State.Assert(_handoverTimeout is null, () => "The endpoint already declared that it hands over between processes: it declares it once.");
      Argument.Assert(!timeout.IsInfinite && timeout.Value > TimeSpan.Zero,
                      () => "A start that requests the endpoint waits for the process running it to stop and hand it over: as long as that process's whole stop may take, and no longer. "
                          + "So it waits some time, and not without end, which would hide a process that never hands over, such as one that doesn't declare it, and keep every other process that requests it meanwhile waiting behind it.");
      _handoverTimeout = timeout;
      return this;
   }

   ///<summary>Adds work that runs each time the endpoint starts: once this process has claimed the endpoint, and<br/>
   /// before the endpoint handles or receives anything. Use it for work that only the process that runs the<br/>
   /// endpoint may do, such as loading a memory image state store. If the work throws, the start fails, and the<br/>
   /// endpoint stops.</summary>
   ///<remarks>Can be called several times: the work runs in the order it was added. The work can publish and send<br/>
   /// in a unit of work, but reaches only endpoints that this endpoint has discovered before: it discovers others<br/>
   /// only after the work. A tommand that no known endpoint handles waits for the handler-availability timeout,<br/>
   /// and then throws.</remarks>
   ///<param name="work">Gets the endpoint's resolver, and a token that is cancelled when the start is cancelled or<br/>
   /// the endpoint is stopped.</param>
   public ExactlyOnceEndpointBuilder OnClaimed(Func<IRootResolver, CancellationToken, Task> work)
   {
      AssertCompositionOpen();
      _claimCallbacks.Add(work);
      return this;
   }

   ///<summary>Adds work that runs when another process requests the endpoint, before the endpoint stops to hand<br/>
   /// itself over. Use it to stop the application's own work that uses the endpoint, such as loops, timers or<br/>
   /// hosted services that publish or send. Requires <see cref="EnableProcessHandover"/>: otherwise, building the<br/>
   /// endpoint throws.</summary>
   ///<remarks>
   /// <para>Can be called several times: the work runs in the order it was added, also after earlier work has<br/>
   /// thrown. The endpoint still runs, so the work can publish and send. The endpoint waits for the work, however<br/>
   /// long it takes, but the process that requested the endpoint waits only for its own timeout. If the work<br/>
   /// throws, the endpoint hands itself over all the same, and <see cref="IEndpoint.Stopped"/> faults with the<br/>
   /// exception.</para>
   /// <para>The work must not stop or dispose the endpoint: the stop would wait for the work, and the work for the<br/>
   /// stop.</para>
   /// <para>The work does not run when the application stops the endpoint itself, or when the request comes before<br/>
   /// the endpoint has started.</para>
   ///</remarks>
   ///<param name="work">Gets the endpoint's resolver, and a token that is cancelled when no process requests the<br/>
   /// endpoint any more, or when a stop that began meanwhile is forced. In both cases, the endpoint still stops<br/>
   /// once the work has ended. It runs on a thread-pool thread, without an ambient transaction.</param>
   public ExactlyOnceEndpointBuilder OnHandoverRequested(Func<IRootResolver, CancellationToken, Task> work)
   {
      AssertCompositionOpen();
      _handoverRequestCallbacks.Add(work);
      return this;
   }

   //todo:review: This just dealing in an IComponentRegistrar feels questionable
   ///<summary>Configures the domain database that the endpoint uses, such as with<br/>
   /// <c>registrar.PgSqlDomainDatabase("Accounts").PgSqlTessagingSqlLayer()</c>. Must be called exactly once. The<br/>
   /// endpoint stores its inbox and outbox there, so that a handler's changes to the domain's data commit in the<br/>
   /// same transaction.</summary>
   public ExactlyOnceEndpointBuilder ConfigurePersistence(Action<IComponentRegistrar> registerDomainDatabase)
   {
      AssertCompositionOpen();
      State.Assert(_registerDomainDatabase is null, () => "The endpoint already declared the domain database it joins — an endpoint joins exactly one.");
      _registerDomainDatabase = registerDomainDatabase;
      return this;
   }

   private protected override void AssertConfigurationComplete()
   {
      base.AssertConfigurationComplete();
      State.Assert(_registerDomainDatabase is not null,
                   () => "The endpoint declares no domain database. An exactly-once endpoint's durable vertical — inbox, outbox, durably stored known peers — lives in the domain database it joins: declare it in the environment's ConfigureDomainDatabase, e.g. endpointBuilder.ConfigurePersistence(registrar => registrar.PgSqlDomainDatabase(...).PgSqlTessagingSqlLayer()). An endpoint that deliberately persists nothing is a best-effort endpoint instead (BestEffortEndpointDeclaration).");
      State.Assert(_handoverRequestCallbacks.Count == 0 || _handoverTimeout != null,
                   () => $"The endpoint declares work to run when requested to hand over ({nameof(OnHandoverRequested)}), but not that it hands over between processes ({nameof(EnableProcessHandover)}): "
                       + "no process requests it to hand over, so the work would never run. Declare both, or neither, as in a build of the application that never gives up the endpoint.");
   }

   private protected override void RegisterTierComponents()
   {
      //Computed here, so that an endpoint name that can't be used for table names throws when the endpoint is built, not when the
      //table set is first resolved.
      _ = EndpointTableSet.FromEndpoint(Configuration);
      //Registered before the domain database is declared. The database's Tessaging SQL layer adds the endpoint's tables to the
      //schema only if the container has this registration. A container without an endpoint, such as the one in which a migration
      //of the database's serialized data runs, doesn't have it.
      Registrar.Register(Singleton.For<EndpointTableSet>().CreatedBy((EndpointTableNumbering numbering) => numbering.GetTableSet(Configuration)));
      Registrar.Register(Singleton.For<TommandRunnerLockDomain>().Instance(new TommandRunnerLockDomain(_tommandRunnerLockFolder ?? _testTommandRunnerLockFolder)),
                         Singleton.For<TommandAttemptRecorder>().CreatedBy((IIndependentLocalTypermediaNavigator navigator) =>
                            new TommandAttemptRecorder(navigator.Execute, navigator.ExecuteAsync)),
                         Singleton.For<RetryPolicy>().Instance(_retryPolicy ?? ExactlyOnce.RetryPolicy.Default),
                         Singleton.For<OrderingPartitioner>().CreatedBy((FatalFailures fatalFailures) => new OrderingPartitioner(_partitioner, Configuration, fatalFailures)));
      _registerDomainDatabase!(Registrar);
      Registrar.EndpointProcessLock(_handoverTimeout)
               .Outbox(RequiredPeerIds)
               .Inbox()
               .RemovedTypesGuard()
               .UnitOfWorkTommandSender()
               .IndependentTommandSender()
               .ExactlyOnceTessagingRequestHandlers();
      if(_partitioner != null) Registrar.OrderingPartitions();
   }

   internal ExactlyOnceEndpoint Build() =>
      BuildEndpoint(container =>
      {
         InitializeEndpointTables(container);
         return new ExactlyOnceEndpoint(container, Configuration, AddressAnnouncers, EndpointRegistry, [.._claimCallbacks], [.._handoverRequestCallbacks]);
      });

   static void InitializeEndpointTables(IDependencyInjectionContainer container)
   {
      container.RootResolver.Resolve<EndpointTableSet>();
      container.RootResolver.Resolve<EndpointSchemaManager>();
   }
}
