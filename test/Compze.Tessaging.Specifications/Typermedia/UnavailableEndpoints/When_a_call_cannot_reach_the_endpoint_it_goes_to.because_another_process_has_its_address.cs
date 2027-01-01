using System.Collections.Concurrent;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract partial class When_a_call_cannot_reach_the_endpoint_it_goes_to
{
   public abstract class because_another_process_has_its_address : at_an_address_that_leads_to_a_process_again_later
   {
      DeliveryRelay.Interruption _repeatedQuery = null!;

      private protected abstract Task<EndpointAddress> StartOtherProcessAsync();

      private protected abstract IReadOnlyList<string> ExecutedByOtherProcess { get; }

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _repeatedQuery = Relay.SwitchToUnidentified(await StartOtherProcessAsync());
      }

      private protected async Task AssertOnlyServerExecutesAsync(string tessageType, Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         Relay.SwitchTo(Server.Endpoint.Address!);
         _repeatedQuery.Forward();
         await ReconcileUntilCompletedAsync(outcome);

         Server.Executed.Must().SequenceEqual([tessageType]);
         ExecutedByOtherProcess.Must().BeEmpty();
      }

      private protected Task AssertOnlyServerExecutesAsynchronousTueryAsync() =>
         AssertOnlyServerExecutesAsync(nameof(NumberTuery), navigator => navigator.GetAsync(new NumberTuery()));

      private protected Task AssertOnlyServerExecutesSynchronousTueryAsync() =>
         AssertOnlyServerExecutesAsync(nameof(NumberTuery), navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      private protected Task AssertOnlyServerExecutesTommandWithResultAsync() =>
         AssertOnlyServerExecutesAsync(nameof(RecordNumberTommand), navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));

      private protected Task AssertOnlyServerExecutesVoidTommandAsync() =>
         AssertOnlyServerExecutesAsync(nameof(RecordNumberVoidTommand), async navigator =>
         {
            await navigator.PostAsync(RecordNumberVoidTommand.Create(1));
            return new NumberResource();
         });
   }

   public class because_another_endpoint_has_its_address : because_another_process_has_its_address
   {
      readonly EndpointWithSameHandlers _other = new();

      private protected override IReadOnlyList<string> ExecutedByOtherProcess => _other.Executed;

      private protected override async Task<EndpointAddress> StartOtherProcessAsync() => (await StartOtherServerAsync(_other)).Address!;

      [PCTForEachCaller] public Task only_the_endpoint_it_goes_to_executes_an_asynchronous_tuery_once_it_can_be_reached_again() => AssertOnlyServerExecutesAsynchronousTueryAsync();
      [PCTForEachCaller] public Task only_the_endpoint_it_goes_to_executes_a_synchronous_tuery_once_it_can_be_reached_again() => AssertOnlyServerExecutesSynchronousTueryAsync();
      [PCTForEachCaller] public Task only_the_endpoint_it_goes_to_executes_a_tommand_with_a_result_once_it_can_be_reached_again() => AssertOnlyServerExecutesTommandWithResultAsync();
      [PCTForEachCaller] public Task only_the_endpoint_it_goes_to_executes_a_void_tommand_once_it_can_be_reached_again() => AssertOnlyServerExecutesVoidTommandAsync();

      [PCTForEachCaller] public async Task it_fails_when_the_timeout_ends_naming_both_endpoints()
      {
         var outcome = await StartWaitingCallAsync(navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));
         await AdvanceToEndOfTimeoutAsync(outcome, remaining: HandlerTimeout);
         var failure = await GetFailureAsync<HandlerUnavailableException>(outcome);
         failure.InnerException.Must().BeAssignableTo<IOException>().Actual.Message.Must().Contain(ServerDeclaration.Id.ToString()).Contain(EndpointWithSameHandlers.Id.ToString());
      }

      sealed class EndpointWithSameHandlers : BestEffortEndpointDeclaration<EndpointWithSameHandlers>, IEndpointIdentity
      {
         public static string Name => nameof(EndpointWithSameHandlers);
         public static EndpointId Id { get; } = new(Guid.Parse("70f3b2c4-1d58-4e9a-a6c7-5b0e8d2f9134"));

         readonly ConcurrentQueue<string> _executed = new();
         internal IReadOnlyList<string> Executed => [.._executed];

         protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();

         protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((NumberTuery _) => Record(nameof(NumberTuery)));

         protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) => handle
            .ForTommand((RecordNumberTommand _) => Record(nameof(RecordNumberTommand)))
            .ForTommand((RecordNumberVoidTommand _) => { Record(nameof(RecordNumberVoidTommand)); });

         NumberResource Record(string tessageType)
         {
            _executed.Enqueue(tessageType);
            return new NumberResource();
         }
      }
   }

   public class because_another_instance_of_it_that_discovery_has_not_identified_yet_has_its_address : because_another_process_has_its_address
   {
      ServerInstance _other = null!;

      private protected override IReadOnlyList<string> ExecutedByOtherProcess => _other.Executed;

      private protected override async Task<EndpointAddress> StartOtherProcessAsync()
      {
         _other = await StartServerInstanceAsync();
         return _other.Endpoint.Address!;
      }

      [PCTForEachCaller] public Task only_the_instance_it_goes_to_executes_an_asynchronous_tuery_once_it_can_be_reached_again() => AssertOnlyServerExecutesAsynchronousTueryAsync();
      [PCTForEachCaller] public Task only_the_instance_it_goes_to_executes_a_synchronous_tuery_once_it_can_be_reached_again() => AssertOnlyServerExecutesSynchronousTueryAsync();
      [PCTForEachCaller] public Task only_the_instance_it_goes_to_executes_a_tommand_with_a_result_once_it_can_be_reached_again() => AssertOnlyServerExecutesTommandWithResultAsync();
      [PCTForEachCaller] public Task only_the_instance_it_goes_to_executes_a_void_tommand_once_it_can_be_reached_again() => AssertOnlyServerExecutesVoidTommandAsync();
   }
}
