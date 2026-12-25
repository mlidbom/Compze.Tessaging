using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tests.Infrastructure;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.ProcessHandover;

public abstract class Given_a_running_instance_of_an_endpoint_that_hands_over_and_takes_part_in_a_registry : UniversalTestBase
{
   readonly IDependencyInjectionContainer _root;
   readonly FakeTimeProvider _clock = new();
   readonly TemporaryEndpointRegistry _registry;
   readonly SharedVocab _vocab = new();

   private protected VocabEndpointInstance FirstInstance { get; }
   private protected VocabEndpointInstance SecondInstance { get; }

   protected Given_a_running_instance_of_an_endpoint_that_hands_over_and_takes_part_in_a_registry()
   {
      _registry = new TemporaryEndpointRegistry(_clock);
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      _root = builder.Build();
      FirstInstance = new VocabEndpointInstance(_root, _vocab, WaitTimeout.Seconds(30), registry: _registry.Registry);
      SecondInstance = new VocabEndpointInstance(_root, _vocab, WaitTimeout.Seconds(30), registry: _registry.Registry);
   }

   protected override async Task InitializeAsyncInternal() => await FirstInstance.Endpoint.StartAsync();

   private protected Task<EndpointAddress?> LookupEndpointAsync() => _registry.Registry.GetAddressAsync(VocabEndpoint.Id);

   protected override async Task DisposeAsyncInternal()
   {
      await SecondInstance.DisposeAsync();
      await FirstInstance.DisposeAsync();
      await _root.DisposeAsync();
      _registry.Dispose();
   }

   public class when_the_first_stops_for_a_successor_that_never_announces : Given_a_running_instance_of_an_endpoint_that_hands_over_and_takes_part_in_a_registry
   {
      [PCT] public async Task a_client_in_another_registry_instance_waits_for_only_the_remaining_time()
      {
         await FirstInstance.Endpoint.HandOverToSuccessorAsync(TimeSpan.FromMinutes(3));
         _clock.Advance(TimeSpan.FromMinutes(2));
         using var client = _registry.OpenAnotherInstance();
         using var lookupCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
         var lookup = client.GetAddressAsync(VocabEndpoint.Id, lookupCancellation.Token);
         _clock.Advance(TimeSpan.FromSeconds(59));
         lookup.IsCompleted.Must().BeFalse();
         _clock.Advance(TimeSpan.FromSeconds(1));
         (await lookup).Must().BeNull();
      }
   }

   public class when_the_second_starts_and_a_client_looks_the_endpoint_up_while_the_second_is_held_in_its_work_when_claimed : Given_a_running_instance_of_an_endpoint_that_hands_over_and_takes_part_in_a_registry
   {
      bool _wasLookupCompletedDuringClaim;
      EndpointAddress? _returnedAddress;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         SecondInstance.ClaimCallbackGate.Close();
         Task startTask = Task.CompletedTask;
         Task<EndpointAddress?> lookup;
         try
         {
            startTask = SecondInstance.Endpoint.StartAsync();
            await SecondInstance.ClaimCallbackGate.AwaitQueueLengthEqualToAsync(1);
            await FirstInstance.Endpoint.Stopped;
            lookup = LookupEndpointAsync();
            _wasLookupCompletedDuringClaim = lookup.IsCompleted;
         }
         finally
         {
            SecondInstance.ClaimCallbackGate.Open();
            await startTask;
         }

         _returnedAddress = await lookup;
      }

      [PCT] public void the_client_waits_for_the_second_and_gets_its_address() =>
         (_wasLookupCompletedDuringClaim, _returnedAddress).Must().Be((false, SecondInstance.Endpoint.Address));
   }
}
