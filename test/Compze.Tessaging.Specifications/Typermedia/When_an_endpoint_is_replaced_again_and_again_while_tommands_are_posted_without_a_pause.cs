using System.Collections.Concurrent;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting.SameMachine;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;

namespace Compze.Tessaging.Specifications.Typermedia;

public class When_an_endpoint_is_replaced_again_and_again_while_tommands_are_posted_without_a_pause
{
   const int CallerCount = 8;
   const int ReplacementCount = 5;
   static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(60);

   [PCT] public async Task every_tommand_is_executed_exactly_once_and_no_post_fails()
   {
      using var announcements = new TemporaryEndpointRegistry();
      var executed = new ConcurrentQueue<int>();
      var posted = 0;
      using var replacementsCompleted = new CancellationTokenSource();

      var process = await StartProcessAsync(announcements.Registry, executed);
      await using(var client = MatrixTypermediaClient.Build(announcements.Registry, registrar => registrar.RequireTessagingSpecificationTypeMappings()))
      {
         var callers = Enumerable.Range(0, CallerCount).Select(_ => Task.Run(() => PostUntilReplacedAsync(client.Navigator))).ToArray();
         for(var replacement = 0; replacement < ReplacementCount; replacement++)
         {
            var previousExecutedCount = executed.Count;
            while(executed.Count < previousExecutedCount + CallerCount && !callers.Any(it => it.IsCompleted)) await Task.Delay(1);
            await process.DisposeAsync();
            process = await StartProcessAsync(announcements.Registry, executed);
         }
         await replacementsCompleted.CancelAsync();
         await Task.WhenAll(callers).WaitAsync(WaitTimeout);
      }
      await process.DisposeAsync();

      executed.Order().Must().SequenceEqual(Enumerable.Range(1, posted));

      async Task PostUntilReplacedAsync(IRemotableTypermediaNavigator navigator)
      {
         while(!replacementsCompleted.IsCancellationRequested) await navigator.PostAsync(RecordNumberTommand.Create(Interlocked.Increment(ref posted)));
      }
   }

   static async Task<BestEffortEndpoint> StartProcessAsync(InterprocessEndpointRegistry registry, ConcurrentQueue<int> executed)
   {
      var process = new Recorder(registry, executed).Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      await process.StartAsync();
      return process;
   }

   sealed class Recorder(InterprocessEndpointRegistry registry, ConcurrentQueue<int> executed) : BestEffortEndpointDeclaration<Recorder>, IEndpointIdentity
   {
      readonly InterprocessEndpointRegistry _registry = registry;
      readonly ConcurrentQueue<int> _executed = executed;
      public static string Name => nameof(Recorder);
      public static EndpointId Id { get; } = new(Guid.Parse("c36c1f8b-4a86-4d0a-9c53-0a2f8f0f7d1e"));
      protected override void Declare(BestEffortEndpointBuilder endpoint) => endpoint.AnnounceAddressTo(_registry);
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();

      protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) => handle.ForTommand((RecordNumberTommand tommand) =>
      {
         _executed.Enqueue(tommand.Number);
         return new NumberResource { Value = tommand.Number };
      });
   }
}
