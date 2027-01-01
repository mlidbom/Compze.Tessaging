using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle;

public class When_the_disposal_of_an_endpoint_times_out_while_a_second_start_waits_for_the_first : EndpointStartSpecification
{
   static readonly TimeSpan StopGracePeriod = TimeSpan.FromSeconds(30);

   readonly TimerGatingFakeTimeProvider _clock = new();
   readonly HeldStartDeclaration _declaration;
   readonly ExactlyOnceEndpoint _endpoint;
   TaskStatus _firstStartStatus;
   TaskStatus _secondStartStatus;

   public When_the_disposal_of_an_endpoint_times_out_while_a_second_start_waits_for_the_first()
   {
      _declaration = new HeldStartDeclaration(_clock);
      _endpoint = CreateEndpoint(_declaration, AnnouncerEnvironment);
   }

   protected override async Task InitializeAsyncInternal()
   {
      var firstStart = _endpoint.StartAsync();
      await _declaration.AwaitStartHeldAsync();
      var secondStart = _endpoint.StartAsync();
      try
      {
         var disposal = _endpoint.DisposeAsync().AsTask();
         (await InvokingAsync(() => _clock.AdvanceUntilCompletedAsync(disposal, StopGracePeriod)).Must().ThrowAsync<TimeoutException>())
           .Which.Message.Must().Contain("waiting for startup");
      }
      finally { _declaration.ReleaseStart(); }

      _firstStartStatus = await GetStartupStatusAsync(firstStart);
      _secondStartStatus = await GetStartupStatusAsync(secondStart);
   }

   [PCT] public void the_first_start_ends_cancelled() => _firstStartStatus.Must().Be(TaskStatus.Canceled);

   [PCT] public void the_second_start_ends_cancelled() => _secondStartStatus.Must().Be(TaskStatus.Canceled);
}
