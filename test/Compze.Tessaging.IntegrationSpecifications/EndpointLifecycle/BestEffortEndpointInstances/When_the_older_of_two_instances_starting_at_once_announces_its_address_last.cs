using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tests.Infrastructure;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.Hosting;
using static Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle.BestEffortEndpointInstances.EndpointInstances;

// ReSharper disable InconsistentNaming for testing
#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle.BestEffortEndpointInstances;

public class When_the_older_of_two_instances_starting_at_once_announces_its_address_last : UniversalTestBase
{
   static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(30);
   static readonly TimeSpan InstanceCreationDelay = TimeSpan.FromMilliseconds(10);

   readonly TemporaryEndpointRegistry _registry = new();
   readonly List<BestEffortEndpoint> _endpoints = [];
   BestEffortEndpoint _olderInstance = null!;
   BestEffortEndpoint _newerInstance = null!;
   EndpointAddress _newerInstanceAddress = null!;
   Task _olderInstanceStartup = null!;

   protected override async Task InitializeAsyncInternal()
   {
      _olderInstance = BuildRegistryParticipant(new EndpointInstances.OlderInstanceDeclaration());
      await Task.Delay(InstanceCreationDelay);
      _newerInstance = BuildRegistryParticipant(new EndpointInstances.NewerInstanceDeclaration());

      await _newerInstance.StartAsync();
      _newerInstanceAddress = _newerInstance.Address!;
      //If the older instance discovers the newer one during the initial discovery of its start, the start fails and the instance stops.
      //If it discovers it later, it stops because of a fatal failure. If the start hasn't completed by then, it fails too.
      _olderInstanceStartup = _olderInstance.StartAsync();
      await _olderInstanceStartup.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      await _olderInstance.Stopped.WaitAsync(StartupTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
   }

   BestEffortEndpoint BuildRegistryParticipant(IBestEffortEndpointDeclaration declaration)
   {
      var endpoint = declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithRegistryParticipation(_registry.Registry));
      _endpoints.Add(endpoint);
      return endpoint;
   }

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var endpoint in _endpoints) await endpoint.DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); //Disposing the older instance throws the failure that stopped it.
      _registry.Dispose();
   }

   IReadOnlyList<string> OlderInstanceFailureMessages =>
      _olderInstance.Stopped.IsFaulted ? GetStopFailureMessages(_olderInstance) : [.._olderInstanceStartup.Exception?.Flatten().InnerExceptions.Select(it => it.Message) ?? []];

   [PCT] public void the_older_instance_is_not_running() => _olderInstance.IsRunning.Must().BeFalse();

   [PCT] public void what_stopped_it_says_that_a_newer_instance_at_the_newer_instances_address_supersedes_it() =>
      OlderInstanceFailureMessages.Must().Satisfy(it => it.Any(message => message.Contains($"stops, because a newer instance of it is running at {_newerInstanceAddress.Uri}.", StringComparison.Ordinal)));

   [PCT] public void the_newer_instance_runs_on() => new { _newerInstance.IsRunning, HasStopped = _newerInstance.Stopped.IsCompleted }.Must().Satisfy(it => it.IsRunning && !it.HasStopped);
}
