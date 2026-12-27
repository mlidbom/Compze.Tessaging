using Compze.Must;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle;
using Compze.Tests.Infrastructure.SystemBX;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.ProcessHandover;

public partial class Given_a_running_instance_of_an_exactly_once_endpoint
{
   public class when_the_database_server_ends_the_session_holding_the_firsts_process_lock() : Given_a_running_instance_of_an_exactly_once_endpoint(firstHandoverTimeout: null)
   {
      private protected Exception? FirstDisposalException;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         ServerDatabaseSessions.EndProcessLockSessions(DomainDatabase);
      }

      public class and_the_first_is_disposed_at_once : when_the_database_server_ends_the_session_holding_the_firsts_process_lock
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            FirstDisposalException = await FirstInstance.DisposeAndCaptureFailureAsync();
         }

         [PCT] public void the_disposal_throws_nothing() => (FirstDisposalException?.ToString()).Must().BeNull();
      }

      public class and_the_first_stops_on_the_loss_of_its_process_lock_and_is_then_disposed : when_the_database_server_ends_the_session_holding_the_firsts_process_lock
      {
         static readonly TimeSpan KeepaliveInterval = TimeSpan.FromSeconds(30);
         string? _firstStopFailure;

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            FirstInstance.Clock.Advance(KeepaliveInterval);
            await FirstInstance.Endpoint.Stopped.AwaitCompletionWithinAsync(TimeSpan.FromSeconds(30));
            _firstStopFailure = FirstInstance.Endpoint.Stopped.Exception?.ToString();
            FirstDisposalException = await FirstInstance.DisposeAndCaptureFailureAsync();
         }

         [PCT] public void its_Stopped_faults_saying_the_session_holding_its_process_lock_died() =>
            _firstStopFailure.Must().Contain($"The database session that held the process lock of endpoint '{VocabEndpoint.Name}'");

         [PCT] public void the_disposal_throws_nothing() => (FirstDisposalException?.ToString()).Must().BeNull();
      }
   }
}
