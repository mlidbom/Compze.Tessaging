using Compze.Internals.Contracts.Exceptions;
using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._private.EndpointCatalog;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.InternalSpecifications;

public partial class When_forced_stop_races_an_inbox_failure
{
   [PCT] public async Task a_failed_writer_shutdown_holds_the_process_lock_after_endpoint_disposal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      await using var retiringHost = MatrixEndpointHost.Create(root);
      var endpoint = retiringHost.RegisterEndpoint(new Receiver());
      await retiringHost.StartAsync();
      var processLock = endpoint.ServiceLocator.Resolve<EndpointProcessLock>();
      try
      {
         //Force the real durable-sending phase to fail its state assertion on its second stop.
         await endpoint.ServiceLocator.Resolve<IOutbox>().StopAsync();
         await InvokingAsync(() => endpoint.StopAsync()).Must().ThrowAsync<StateAssertionFailedException>();
         await endpoint.DisposeAsync(); //Throws nothing, because the stop already threw the failure.
         await using var competingHost = MatrixEndpointHost.Create(root);
         var competingEndpoint = competingHost.RegisterEndpoint(new Receiver());
         await InvokingAsync(() => competingEndpoint.StartAsync()).Must().ThrowAsync<EndpointAlreadyRunningInAnotherProcessException>();
      }
      finally
      {
         //The specification stopped the outbox itself and sent nothing, so nothing can still be writing. The process lock can be
         //released now that the rejection has been verified.
         await processLock.ReleaseAsync();
      }
   }

   [PCT] public async Task a_fatal_stop_reports_the_failure_and_retained_lock_while_the_inbox_handler_is_still_running()
   {
      await using var host = MatrixEndpointHost.Create();
      var receiver = new Receiver { Failure = new InvalidOperationException("Handler released during forced stop") };
      var endpoint = host.RegisterEndpoint(receiver);
      var sql = endpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      await sql.InitAsync();
      await AdmitAsync(endpoint, sql, new PersistentlyFailingTommand(), new EndpointId(Guid.NewGuid()), 1);
      await host.StartAsync();
      var handlerToken = await receiver.Entered.Task.WaitAsync(TestTimeout);
      var cancelled = NewSignal();
      using var cancellationRegistration = handlerToken.Register(() => cancelled.TrySetResult());
      var fatalFailure = new IOException("The endpoint lost its infrastructure connection.");
      TimeoutException stopTimeout;
      var laterFailure = new IOException("Another failure occurred during cleanup.");
      try
      {
         endpoint.ServiceLocator.Resolve<FatalFailures>().Report(fatalFailure);
         await cancelled.Task.WaitAsync(TestTimeout);
         var earlyFatalStopException = await host.AwaitFatalStopAsync(endpoint, TestTimeout);
         earlyFatalStopException.Message.Must().Contain(Receiver.Name).Contain("Work is still running").Contain("process lock is still held");
         stopTimeout = (await InvokingAsync(() => endpoint.StopAsync().WaitAsync(TestTimeout)).Must().ThrowAsync<TimeoutException>()).Which;
         earlyFatalStopException.Flatten().InnerExceptions.Must().SequenceEqual([fatalFailure, stopTimeout]);
         (await InvokingAsync(() => host.Stopped.WaitAsync(TestTimeout)).Must().ThrowAsync<StoppedOnFatalFailureException>()).Which.Must().Be(earlyFatalStopException);
         endpoint.StoppingFinished.IsCompleted.Must().BeFalse();
         endpoint.ServiceLocator.Resolve<FatalFailures>().Report(laterFailure);
      }
      finally { receiver.Release.TrySetResult(); }

      var finalFatalStopException = (await InvokingAsync(() => endpoint.StoppingFinished.WaitAsync(TestTimeout)).Must().ThrowAsync<StoppedOnFatalFailureException>()).Which;
      finalFatalStopException.Flatten().InnerExceptions.Must().SequenceEqual([fatalFailure, laterFailure, stopTimeout]);
      (await InvokingAsync(() => endpoint.StopAsync()).Must().ThrowAsync<StoppedOnFatalFailureException>()).Which.Must().Be(finalFatalStopException);
      var disposalException = (await InvokingAsync(() => host.DisposeWithoutAwaitingTessagesInFlightAsync()).Must().ThrowAsync<AggregateException>()).Which;
      disposalException.Flatten().InnerExceptions.Contains(laterFailure).Must().BeTrue();
   }
}
