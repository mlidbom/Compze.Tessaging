using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.Hosting;
using Compze.Threading;
using Compze.Threading.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.ProcessHandover;

public abstract class Given_a_running_instance_of_an_endpoint_that_hands_over_and_a_peer_that_requests_its_vocabs_meaning : UniversalTestBase
{
   readonly IDependencyInjectionContainer _root;
   readonly TemporaryEndpointRegistry _registry = new();
   readonly SharedVocab _vocab = new();
   readonly BestEffortEndpoint _peer;

   private protected VocabEndpointInstance FirstInstance { get; }
   private protected VocabEndpointInstance SecondInstance { get; }

   protected Given_a_running_instance_of_an_endpoint_that_hands_over_and_a_peer_that_requests_its_vocabs_meaning()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      _root = builder.Build();
      FirstInstance = new VocabEndpointInstance(_root, _vocab, WaitTimeout.Seconds(30), registry: _registry.Registry);
      SecondInstance = new VocabEndpointInstance(_root, _vocab, WaitTimeout.Seconds(30));
      _peer = new VocabReader().Build(_root.CreateCloneContainerBuilder(), MatrixBestEffortEnvironment.WithDiscovery(_registry.Registry));
   }

   protected override async Task InitializeAsyncInternal()
   {
      await FirstInstance.Endpoint.StartAsync();
      FirstInstance.ChangeMeaning("to eat", onPrepare: () => {});
      await _peer.StartAsync();
      await _peer.AwaitReadinessAsync(ReadinessTypes.From(typeof(VocabMeaningTuery)));
   }

   private protected async Task<string> GetVocabMeaningFromPeerAsync() =>
      (await _peer.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new VocabMeaningTuery(), deadline: RemoteCallDeadline.Seconds(10))).Meaning;

   protected override async Task DisposeAsyncInternal()
   {
      await _peer.DisposeAsync();
      await SecondInstance.DisposeAsync();
      await FirstInstance.DisposeAsync();
      await _root.DisposeAsync();
      _registry.Dispose();
   }

   public class when_the_second_starts_and_the_peer_requests_the_meaning_from_the_first_while_the_firsts_handover_request_callback_is_held : Given_a_running_instance_of_an_endpoint_that_hands_over_and_a_peer_that_requests_its_vocabs_meaning
   {
      readonly IThreadGate _firstHandoverGate = IThreadGate.NewClosed(WaitTimeout.Seconds(30), "the first's handover request callback");
      string _returnedMeaning = "";

      public when_the_second_starts_and_the_peer_requests_the_meaning_from_the_first_while_the_firsts_handover_request_callback_is_held() =>
         FirstInstance.HandoverRequestCallback = cancellationToken => _firstHandoverGate.AwaitPassThroughAsync(cancellationToken);

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         Task startTask = Task.CompletedTask;
         try
         {
            startTask = SecondInstance.Endpoint.StartAsync();
            await _firstHandoverGate.AwaitQueueLengthEqualToAsync(1);
            _returnedMeaning = await GetVocabMeaningFromPeerAsync();
         }
         finally
         {
            _firstHandoverGate.Open();
            await startTask;
         }
      }

      [PCT] public void the_first_returns_the_meaning_while_its_handover_request_callback_runs() => _returnedMeaning.Must().Be("to eat");

      [PCT] public void the_second_runs() => SecondInstance.Endpoint.IsRunning.Must().BeTrue();
   }
}
