using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting;
using Compze.Internals.Testing;
using Compze.Internals.Testing.Utilities.Awaiting;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.SameMachine;
using Compze.Threading;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle;

public class When_the_token_of_a_start_is_cancelled : EndpointStartSpecification
{
   readonly CancellationTokenSource _startupCancellation = new();
   NonRespondingPeer? _nonRespondingPeer;
   readonly EndpointId _nonRespondingPeerId = new(Guid.NewGuid());

   protected override async Task DisposeAsyncInternal()
   {
      await base.DisposeAsyncInternal();
      if(_nonRespondingPeer != null) await _nonRespondingPeer.DisposeAsync();
      _startupCancellation.Dispose();
   }

   void AnnounceNonRespondingPeer()
   {
      _nonRespondingPeer = NonRespondingPeer.StartListeningOnMatrixTransport();
      Registry.AnnounceEndpointAddress(_nonRespondingPeerId, _nonRespondingPeer.Address);
   }

   async Task AwaitStartupDiscoveryRequestAsync()
   {
      using var requestCancellation = new CancellationTokenSource(StartupTimeout);
      await _nonRespondingPeer!.AwaitRequestAsync(requestCancellation.Token);
   }

   void RetractNonRespondingPeer() => Registry.RetractEndpointAddress(_nonRespondingPeerId, _nonRespondingPeer!.Address);

   public class before_an_exactly_once_endpoint_is_started_with_it : When_the_token_of_a_start_is_cancelled
   {
      ExactlyOnceEndpoint _endpoint = null!;
      TaskStatus _startupStatus;

      protected override async Task InitializeAsyncInternal()
      {
         _endpoint = CreateDiscoverer();
         await _startupCancellation.CancelAsync();
         _startupStatus = await GetStartupStatusAsync(_endpoint.StartAsync(_startupCancellation.Token));
      }

      [PCT] public void the_start_ends_cancelled() => _startupStatus.Must().Be(TaskStatus.Canceled);

      [PCT] public void its_Stopped_task_has_run_to_completion() => _endpoint.Stopped.Status.Must().Be(TaskStatus.RanToCompletion);

      [PCT] public async Task a_successor_built_from_the_same_declaration_starts() =>
         await CreateDiscoverer().StartAsync().WaitAsync(StartupTimeout);
   }

   public class while_an_exactly_once_endpoints_start_waits_in_initial_discovery_for_a_peers_response : When_the_token_of_a_start_is_cancelled
   {
      ExactlyOnceEndpoint _endpoint = null!;
      EndpointAddress _endpointAddress = null!;
      IReadOnlyList<EndpointAddress> _announcedAddressesAtCancellation = [];
      TaskStatus _startupStatus;

      protected override async Task InitializeAsyncInternal()
      {
         AnnounceNonRespondingPeer();
         _endpoint = CreateDiscoverer();
         var startTask = _endpoint.StartAsync(_startupCancellation.Token);
         await AwaitStartupDiscoveryRequestAsync();
         _endpointAddress = _endpoint.Address!;
         _announcedAddressesAtCancellation = AnnouncedAddresses;
         await _startupCancellation.CancelAsync();
         _startupStatus = await GetStartupStatusAsync(startTask);
      }

      [PCT] public void the_start_had_announced_the_endpoints_address_when_the_token_was_cancelled() =>
         _announcedAddressesAtCancellation.Must().Satisfy(it => it.Contains(_endpointAddress));

      [PCT] public void the_start_ends_cancelled() => _startupStatus.Must().Be(TaskStatus.Canceled);

      [PCT] public void the_endpoints_address_is_retracted_from_the_registry() =>
         AnnouncedAddresses.Must().Satisfy(it => !it.Contains(_endpointAddress));

      [PCT] public void it_has_no_address() => _endpoint.Address.Must().BeNull();

      [PCT] public void it_is_not_running() => _endpoint.IsRunning.Must().BeFalse();

      [PCT] public void its_Stopped_task_has_run_to_completion() => _endpoint.Stopped.Status.Must().Be(TaskStatus.RanToCompletion);

      [PCT] public async Task starting_it_again_fails_loud_stating_that_a_stopped_endpoint_never_starts_again() =>
         (await InvokingAsync(() => _endpoint.StartAsync()).Must().ThrowAsync<InvalidOperationException>())
           .Which.Message.Must().Contain("A stopped endpoint cannot be started again");

      [PCT] public async Task a_successor_built_from_the_same_declaration_is_rejected_since_the_endpoint_holds_its_process_lock_until_it_is_disposed() =>
         await InvokingAsync(() => CreateDiscoverer().StartAsync()).Must().ThrowAsync<EndpointAlreadyRunningInAnotherProcessException>();

      public class and_it_is_then_disposed_and_a_successor_built_from_the_same_declaration_starts : while_an_exactly_once_endpoints_start_waits_in_initial_discovery_for_a_peers_response
      {
         ExactlyOnceEndpoint _successor = null!;

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            RetractNonRespondingPeer();
            await _endpoint.DisposeAsync();
            _successor = CreateDiscoverer();
            await _successor.StartAsync().WaitAsync(StartupTimeout);
         }

         [PCT] public void the_successor_runs_because_the_disposal_released_the_process_lock() => _successor.IsRunning.Must().BeTrue();
      }
   }

   public class and_an_exactly_once_endpoints_start_ends_before_the_cancellation_interrupts_it : When_the_token_of_a_start_is_cancelled
   {
      readonly IThreadGate _cancellationGate = IThreadGate.NewClosed(WaitTimeout.Seconds(30), "the callback that runs before the one that interrupts the start");
      ExactlyOnceEndpoint _endpoint = null!;
      TaskStatus _startupStatus;

      protected override async Task InitializeAsyncInternal()
      {
         var declaration = new HeldStartDeclaration(TimeProvider.System);
         _endpoint = CreateEndpoint(declaration, AnnouncerEnvironment);
         var startTask = _endpoint.StartAsync(_startupCancellation.Token);
         await declaration.AwaitStartHeldAsync();
         await using var blockingCallback = _startupCancellation.Token.Register(() => _cancellationGate.AwaitPassThrough()); //A source runs the callback that was registered last first.
         var cancellation = _startupCancellation.CancelAsync();
         try
         {
            await _cancellationGate.AwaitQueueLengthEqualToAsync(1);
            await declaration.AwaitStartWorkEndedWithoutInterruptionAsync();
         }
         finally
         {
            declaration.ReleaseStart();
            _cancellationGate.Open();
         }

         await cancellation;
         _startupStatus = await GetStartupStatusAsync(startTask);
      }

      [PCT] public void the_start_ends_cancelled() => _startupStatus.Must().Be(TaskStatus.Canceled);

      [PCT] public void its_Stopped_task_has_run_to_completion() => _endpoint.Stopped.Status.Must().Be(TaskStatus.RanToCompletion);
   }

   public class after_an_exactly_once_endpoints_start_completed : When_the_token_of_a_start_is_cancelled
   {
      ExactlyOnceEndpoint _endpoint = null!;

      protected override async Task InitializeAsyncInternal()
      {
         _endpoint = CreateDiscoverer();
         await _endpoint.StartAsync(_startupCancellation.Token).WaitAsync(StartupTimeout);
         await _startupCancellation.CancelAsync();
      }

      [PCT] public void the_endpoint_goes_on_running() => _endpoint.IsRunning.Must().BeTrue();

      [PCT] public void its_address_stays_announced_in_the_registry() =>
         AnnouncedAddresses.Must().Satisfy(it => it.Contains(_endpoint.Address!));

      [PCT] public async Task a_successor_built_from_the_same_declaration_is_rejected_with_EndpointAlreadyRunningInAnotherProcessException() =>
         await InvokingAsync(() => CreateDiscoverer().StartAsync()).Must().ThrowAsync<EndpointAlreadyRunningInAnotherProcessException>();
   }

   public class while_a_host_starts_an_endpoint_that_has_started_and_one_that_waits_in_initial_discovery_for_a_peers_response : When_the_token_of_a_start_is_cancelled
   {
      readonly IEndpointHost _host;
      readonly ExactlyOnceEndpoint _startedEndpoint;
      readonly ExactlyOnceEndpoint _discoveringEndpoint;
      TaskStatus _hostStartupStatus;

      public while_a_host_starts_an_endpoint_that_has_started_and_one_that_waits_in_initial_discovery_for_a_peers_response()
      {
         _host = EndpointHost.Production.Create(() => RootContainer.CreateCloneContainerBuilder());
         _startedEndpoint = _host.RegisterEndpoint(new Announcer(), AnnouncerEnvironment);
         _discoveringEndpoint = _host.RegisterEndpoint(new Discoverer(), DiscovererEnvironment);
      }

      protected override async Task DisposeAsyncInternal()
      {
         await _host.DisposeAsync();
         await base.DisposeAsyncInternal();
      }

      protected override async Task InitializeAsyncInternal()
      {
         AnnounceNonRespondingPeer();
         var startTask = _host.StartAsync(_startupCancellation.Token);
         await AwaitStartupDiscoveryRequestAsync();
         await _startedEndpoint.PollAwaitAsync(it => it.IsRunning);
         await _startupCancellation.CancelAsync();
         _hostStartupStatus = await GetStartupStatusAsync(startTask);
      }

      [PCT] public void the_hosts_start_ends_cancelled() => _hostStartupStatus.Must().Be(TaskStatus.Canceled);

      [PCT] public void both_endpoints_Stopped_tasks_have_run_to_completion() =>
         new { StartedEndpoint = _startedEndpoint.Stopped.Status, DiscoveringEndpoint = _discoveringEndpoint.Stopped.Status }
           .Must().DeepEqual(new { StartedEndpoint = TaskStatus.RanToCompletion, DiscoveringEndpoint = TaskStatus.RanToCompletion });

      [PCT] public void the_registry_announces_only_the_peer_withholding_its_response() =>
         AnnouncedAddresses.Must().Satisfy(it => it.Count == 1 && it[0] == _nonRespondingPeer!.Address);

      public class and_the_host_is_then_disposed_and_successors_built_from_both_declarations_start : while_a_host_starts_an_endpoint_that_has_started_and_one_that_waits_in_initial_discovery_for_a_peers_response
      {
         ExactlyOnceEndpoint _startedEndpointSuccessor = null!;
         ExactlyOnceEndpoint _discoveringEndpointSuccessor = null!;

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            RetractNonRespondingPeer();
            await _host.DisposeAsync();
            _startedEndpointSuccessor = CreateAnnouncer();
            _discoveringEndpointSuccessor = CreateDiscoverer();
            await Task.WhenAll(_startedEndpointSuccessor.StartAsync(), _discoveringEndpointSuccessor.StartAsync()).WaitAsync(StartupTimeout);
         }

         [PCT] public void both_successors_run_because_the_hosts_disposal_released_both_process_locks() =>
            new { StartedEndpointSuccessor = _startedEndpointSuccessor.IsRunning, DiscoveringEndpointSuccessor = _discoveringEndpointSuccessor.IsRunning }
              .Must().DeepEqual(new { StartedEndpointSuccessor = true, DiscoveringEndpointSuccessor = true });
      }
   }
}
