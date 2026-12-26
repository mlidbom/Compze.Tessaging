using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.Tessaging.Endpoints;
using Compze.Hosting;
using Compze.Hosting.SameMachine;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.Peers._internal;
using Compze.Tessaging.Hosting.Testing._private;
using Compze.Threading;
using Compze.Threading.ResourceAccess;

namespace Compze.Tessaging.Hosting.Testing;

///<summary>Hosts endpoints in a test. The endpoints discover each other through a registry that only this host<br/>
/// uses. Disposing the host waits until no tessage is in flight, and throws failures that the test has not<br/>
/// awaited, so that they fail the test.</summary>
///<remarks>
/// <para>To test that handling a tessage fails, await the failure with<br/>
/// <see cref="AwaitHandlingFailureAsync{TTessage}"/>. To test that an endpoint stops on a fatal failure, use<br/>
/// <see cref="AwaitFatalStopAsync"/>. Disposing the host then does not throw that failure.</para>
/// <para>If disposal throws because the stop of an endpoint timed out, the host releases its resources when all<br/>
/// its endpoints have released theirs. If you supplied the root container, dispose the host again to wait for<br/>
/// that, before you dispose the container.</para>
///</remarks>
public class TestingEndpointHost : EndpointHost
{
   static readonly WaitTimeout NoTessagesInFlightTimeout = WaitTimeout.Seconds(10);
   static readonly TimeSpan EndpointDiscoveryTimeout = TimeSpan.FromSeconds(30);
   static readonly TimeSpan HandlingFailureTimeout = TimeSpan.FromSeconds(30);
   static readonly TimeSpan FatalStopTimeout = TimeSpan.FromSeconds(30);

   readonly TessagesInFlightTracker _tessagesInFlightTracker = new();
   readonly IThreadShared<HashSet<Endpoint>> _observedFatalStops = IThreadShared.New(new HashSet<Endpoint>());
   readonly IDependencyInjectionContainer _rootContainer;
   readonly bool _ownsRootContainer;
   readonly InterprocessEndpointRegistry _endpointRegistry;
   readonly TestingEnvironmentWithoutEndpointRegistry _environmentWithoutRegistry;
   readonly TestingEnvironmentWithEndpointRegistry _environmentWithRegistry;

   internal DirectoryInfo EndpointRegistryDirectory { get; }

   TestingEndpointHost(IDependencyInjectionContainer rootContainer, bool ownsRootContainer,
                       Action<IComponentRegistrar> registerTransport,
                       Action<ExactlyOnceEndpointBuilder>? configureDomainDatabase) : base(rootContainer.CreateCloneContainerBuilder)
   {
      _rootContainer = rootContainer;
      _ownsRootContainer = ownsRootContainer;

      EndpointRegistryDirectory = TestProcessDirectory.GetOrCreateSubdirectory("TestingHostEndpointRegistries").CreateSubdirectory(Guid.NewGuid().ToString("N"));
      _endpointRegistry = InterprocessEndpointRegistry.OpenOrCreate(EndpointRegistryDirectory.Name, EndpointRegistryDirectory, rootContainer.RootResolver.Resolve<TimeProvider>());
      _environmentWithoutRegistry = new TestingEnvironmentWithoutEndpointRegistry(_tessagesInFlightTracker, registerTransport, configureDomainDatabase);
      _environmentWithRegistry = new TestingEnvironmentWithEndpointRegistry(_environmentWithoutRegistry, _endpointRegistry);
      Environment = _environmentWithRegistry;
   }

   ///<summary>The host's environment without its registry. Use it for an endpoint that must discover other<br/>
   /// endpoints as it does in production, such as through the registry of another application.</summary>
   ///<remarks>Implement an <see cref="IEndpointEnvironment"/> that delegates to this one, and then configures the<br/>
   /// endpoint's own discovery, such as with <see cref="EndpointBuilder.DiscoverEndpointsThrough"/>. Register the<br/>
   /// endpoint with it. Without that, the endpoint discovers no others, and the host's other endpoints do not<br/>
   /// discover it.</remarks>
   public IEndpointEnvironment EnvironmentWithoutEndpointRegistry => _environmentWithoutRegistry;

   internal override IEndpointEnvironment GetBuildEnvironment(IEndpointEnvironment registeredEnvironment) =>
      new TestTommandRunnerLockEnvironment(registeredEnvironment);

   ///<summary>Creates a host that builds its own root container from <paramref name="rootBuilder"/>. The container<br/>
   /// of each endpoint has the registrations of the root container. Disposing the host disposes the root<br/>
   /// container.</summary>
   ///<param name="rootBuilder">Builds the root container. Register what all endpoints need, such as a pool of test<br/>
   /// databases.</param>
   ///<param name="registerTransport">Registers the transport of each endpoint.</param>
   ///<param name="configureDomainDatabase">Configures the domain database of each exactly-once endpoint, such as<br/>
   /// <see cref="UseDatabasePerEndpointId"/>. Can be null if the environment that the endpoint is registered with<br/>
   /// does it.</param>
   public static TestingEndpointHost Create(IContainerBuilder rootBuilder, Action<IComponentRegistrar> registerTransport,
                                            Action<ExactlyOnceEndpointBuilder>? configureDomainDatabase = null) =>
      new(rootBuilder.Build(), ownsRootContainer: true, registerTransport, configureDomainDatabase);

   ///<summary>Creates a host that uses <paramref name="rootContainer"/> as the root container. Disposing the host<br/>
   /// does not dispose it. Use it in a test that restarts endpoints: with <see cref="UseDatabasePerEndpointId"/>,<br/>
   /// an endpoint in a later host with the same root container gets the same database.</summary>
   ///<param name="rootContainer">The root container. The container of each endpoint has its registrations.</param>
   ///<param name="registerTransport">Registers the transport of each endpoint.</param>
   ///<param name="configureDomainDatabase">Configures the domain database of each exactly-once endpoint. Can be<br/>
   /// null if the environment that the endpoint is registered with does it.</param>
   public static TestingEndpointHost Create(IDependencyInjectionContainer rootContainer, Action<IComponentRegistrar> registerTransport,
                                            Action<ExactlyOnceEndpointBuilder>? configureDomainDatabase = null) =>
      new(rootContainer, ownsRootContainer: false, registerTransport, configureDomainDatabase);

   ///<summary>Gives each exactly-once endpoint a database of its own, with the endpoint's id as the name of its<br/>
   /// connection string. With a pool of test databases in the root container, an endpoint with the same id gets<br/>
   /// the same database for as long as the root container exists.</summary>
   ///<param name="declareDomainDatabase">Declares a domain database with the given connection string name, such as<br/>
   /// with <c>PgSqlDomainDatabase</c>.</param>
   ///<param name="registerSqlLayers">Registers what is stored in the database, such as with<br/>
   /// <c>PgSqlTessagingSqlLayer</c>.</param>
   public static Action<ExactlyOnceEndpointBuilder> UseDatabasePerEndpointId(
      Func<IComponentRegistrar, string, IComponentRegistrar> declareDomainDatabase, Func<IComponentRegistrar, IComponentRegistrar> registerSqlLayers)
   {
      return endpoint => endpoint.ConfigurePersistence(registrar =>
         registerSqlLayers(declareDomainDatabase(registrar, endpoint.Configuration.Id.ToString())));
   }

   ///<summary>Waits until every endpoint in the host's registry has discovered every other one there. Throws a<br/>
   /// <see cref="TimeoutException"/> after 30 seconds. Call it after starting the host if the test depends on<br/>
   /// that, such as before it publishes a tevent that another endpoint must get.</summary>
   ///<remarks>Endpoints that were registered with <see cref="EnvironmentWithoutEndpointRegistry"/> are not<br/>
   /// included. In production, use <see cref="IEndpoint.AwaitReadinessAsync"/> and<br/>
   /// <see cref="EndpointBuilder.RequirePeers"/> instead.</remarks>
   public async Task AwaitEndpointsHaveDiscoveredEachOtherAsync(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var endpoints = Endpoints.OfType<Endpoint>().Where(_environmentWithRegistry.IsRegistryParticipant).ToList();
      var deadline = DateTime.UtcNow + EndpointDiscoveryTimeout;
      foreach(var endpoint in endpoints)
      {
         var peerRegistry = endpoint.ServiceLocator.Resolve<IPeerRegistry>();
         foreach(var other in endpoints.Where(other => !other.Id.Equals(endpoint.Id)))
         {
            while(!peerRegistry.Peers.Any(peer => peer.Id.Equals(other.Id)))
            {
               if(DateTime.UtcNow > deadline) throw new TimeoutException($"Endpoint '{endpoint.Id}' has not discovered endpoint '{other.Id}' within {EndpointDiscoveryTimeout}.");
               await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).caf();
            }
         }
      }
   }

   ///<summary>Waits until no tessage is being delivered or handled, and no tevent is queued for an observer, in<br/>
   /// any endpoint of this host. The endpoints keep running. Use it to test that something does not happen. If you<br/>
   /// expect something to happen, wait for that instead.</summary>
   ///<remarks>
   /// <para>A tessage that waits to be retried is in flight. These are not: a tessage in an offline ordering<br/>
   /// partition, a scheduled tevent that is not due, and an unordered tommand of a nontransactional handler that<br/>
   /// waits to be retried.</para>
   /// <para>New tessages can be in flight once it has returned, if anything still publishes or sends.</para>
   ///</remarks>
   ///<param name="timeout">The longest time to wait. Null means 10 seconds. The method then throws an exception<br/>
   /// that describes what is still in flight.</param>
   public Task AwaitNoTessagesInFlightAsync(TimeSpan? timeout = null)
   {
      return _tessagesInFlightTracker.AwaitNoTessagesInFlightAsync(timeout is {} duration ? new WaitTimeout(duration) : NoTessagesInFlightTimeout);
   }

   ///<summary>Waits until an endpoint of this host marks a tessage of type <typeparamref name="TTessage"/>, or a<br/>
   /// derived type, failed, and returns the failure. Disposing the host then does not throw it.</summary>
   ///<remarks>
   /// <para>A failure from before the call is returned at once. Each failure is returned only once, the earliest<br/>
   /// first.</para>
   /// <para>The endpoint retries the tessage before it marks it failed, so use a retry policy that gives up soon,<br/>
   /// such as <see cref="RetryPolicy.GiveUpAfter"/> with <see cref="TimeSpan.Zero"/>.</para>
   ///</remarks>
   ///<param name="timeout">The longest time to wait. Null means 30 seconds. The method then throws a<br/>
   /// <see cref="TimeoutException"/>.</param>
   public async Task<EndpointHandlingFailure> AwaitHandlingFailureAsync<TTessage>(TimeSpan? timeout = null) where TTessage : ITessage
   {
      var failure = await _tessagesInFlightTracker.AwaitHandlingFailureAsync(typeof(TTessage), new WaitTimeout(timeout ?? HandlingFailureTimeout)).caf();
      return new EndpointHandlingFailure(failure.EndpointId, failure.Exception);
   }

   ///<summary>Waits until <paramref name="endpoint"/> stops on a fatal failure, and returns what<br/>
   /// <see cref="IEndpoint.Stopped"/> faulted with. Disposing the host then does not throw it.</summary>
   ///<param name="endpoint">An endpoint of this host.</param>
   ///<param name="timeout">The longest time to wait. Null means 30 seconds. The method then throws a<br/>
   /// <see cref="TimeoutException"/>.</param>
   ///<exception cref="ArgumentException"><paramref name="endpoint"/> is not an endpoint of this host.</exception>
   ///<exception cref="InvalidOperationException">The endpoint has stopped, but not on a fatal failure.</exception>
   public async Task<AggregateException> AwaitFatalStopAsync(IEndpoint endpoint, TimeSpan? timeout = null)
   {
      var hostedEndpoint = Endpoints.OfType<Endpoint>().SingleOrDefault(it => ReferenceEquals(it, endpoint));
      Contract.Argument.Assert(hostedEndpoint != null, () => "The endpoint does not belong to this host. Only the stop of the host's own endpoints can be awaited.");
      var effectiveTimeout = timeout ?? FatalStopTimeout;
      await endpoint.Stopped.WaitAsync(effectiveTimeout).caf(ConfigureAwaitOptions.SuppressThrowing);
      if(!endpoint.Stopped.IsCompleted) throw new TimeoutException($"Endpoint '{hostedEndpoint.Name}' ({hostedEndpoint.Id}) has not stopped within {effectiveTimeout}.");
      Contract.State.Assert(hostedEndpoint.HasStoppedOnInternalFatalFailure,
                            $"Endpoint '{hostedEndpoint.Name}' ({hostedEndpoint.Id}) stopped, but not because of a fatal failure of its own. The status of its Stopped task is {endpoint.Stopped.Status}: {endpoint.Stopped.Exception}");
      _observedFatalStops.Locked(it => it.Add(hostedEndpoint));
      return (AggregateException)endpoint.Stopped.Exception!.InnerExceptions.Single();
   }

   IReadOnlyList<Exception> GetUnobservedFatalStopExceptions() =>
      _observedFatalStops.Locked(awaited => Endpoints.OfType<Endpoint>()
                                                                     .Where(it => it.HasStoppedOnInternalFatalFailure && !awaited.Contains(it))
                                                                     .Select(it => it.Stopped.Exception!.InnerExceptions.Single())
                                                                     .ToList());

   ///<inheritdoc/>
   protected override ValueTask DisposeAsync(bool disposing) => new(DisposeEndpointsAndHostAsync(AwaitNoTessagesInFlightUnlessStopTimedOutAsync));

   Task AwaitNoTessagesInFlightUnlessStopTimedOutAsync() =>
      Endpoints.OfType<Endpoint>().Any(it => it.IsWaitingAfterStopTimeout) ? Task.CompletedTask : AwaitNoTessagesInFlightAsync();

#pragma warning disable CA1031 // Catches every exception, so that all of them are thrown together in one AggregateException.
   internal override async Task ReleaseHostResourcesAsync()
   {
      //Read after the endpoints have stopped, because a handling attempt that is still running while a stopping endpoint's inbox
      //drains may mark its tessage failed.
      List<Exception> unobservedExceptions = [.._tessagesInFlightTracker.GetUnobservedHandlingExceptions(), ..GetUnobservedFatalStopExceptions()];

      if(_ownsRootContainer)
      {
         try
         {
            await _rootContainer.DisposeAsync().caf();
         }
         catch(Exception e)
         {
            unobservedExceptions.Add(e);
         }
      }

      try
      {
         //Disposed after the endpoints, because they write to the registry when they retract their addresses.
         _endpointRegistry.Dispose();
         //Waits on the system clock, not on the root container's clock: a program releases a file in real time, and a test's fake
         //clock may never advance.
         await EndpointRegistryDirectory.DeleteAfterReleaseAsync(TimeProvider.System).caf();
      }
      catch(Exception e)
      {
         unobservedExceptions.Add(e);
      }

      if(unobservedExceptions.Any())
      {
         throw new AggregateException("Unhandled exceptions in testing endpoint host", unobservedExceptions);
      }
   }
#pragma warning restore CA1031

   ///<summary>Disposes the host without waiting until no tessage is in flight. Use it in a test that leaves<br/>
   /// tessages undelivered or unhandled.</summary>
   public Task DisposeWithoutAwaitingTessagesInFlightAsync() => DisposeEndpointsAndHostAsync();
}
