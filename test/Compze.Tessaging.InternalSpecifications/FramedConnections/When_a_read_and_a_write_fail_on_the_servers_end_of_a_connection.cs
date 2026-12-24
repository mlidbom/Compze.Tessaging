using Compze.Must;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._private.Transport;
using Compze.Tests.Infrastructure;
using Compze.xUnitBDD;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>A read and a write under way on the server's end of a connection fail, each with an exception that doesn't say why. Whether<br/>
/// the server had ended them is what decides how they fail to the server, never what the exception looks like: in each case here the<br/>
/// transport's stream fails them with the same one.</summary>
public abstract class When_a_read_and_a_write_fail_on_the_servers_end_of_a_connection : UniversalTestBase
{
   readonly PendingOperationsStream _transportStream = new();
   readonly IOException _failure = AbortedOperationTcpConnection.CreateAbortedException();
   readonly CancellationTokenSource _serverStops = new();
   readonly ServerConnectionStream _connection;
   readonly Task _read;
   readonly Task _write;

   protected When_a_read_and_a_write_fail_on_the_servers_end_of_a_connection()
   {
      _connection = new ServerConnectionStream(_transportStream);
      _read = _connection.ReadAsync(new byte[1], _serverStops.Token).AsTask();
      _write = _connection.WriteAsync(new byte[1], _serverStops.Token).AsTask();
   }

   async Task FailOperationsAsync()
   {
      _transportStream.FailPendingOperations(_failure);
      await Task.WhenAll(_read, _write).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
   }

   protected override void DisposeInternal()
   {
      _connection.Dispose();
      _serverStops.Dispose();
      base.DisposeInternal();
   }

   public class right_before_the_server_cancels_them : When_a_read_and_a_write_fail_on_the_servers_end_of_a_connection
   {
      protected override async Task InitializeAsyncInternal()
      {
         await FailOperationsAsync();
         await _serverStops.CancelAsync();
      }

      [XF] public async Task the_read_fails_with_the_failure() => (await InvokingAsync(() => _read).Must().ThrowAsync<IOException>()).Which.Must().Be(_failure);
      [XF] public async Task the_write_fails_with_the_failure() => (await InvokingAsync(() => _write).Must().ThrowAsync<IOException>()).Which.Must().Be(_failure);
   }

   public class right_before_the_server_closes_the_connection : When_a_read_and_a_write_fail_on_the_servers_end_of_a_connection
   {
      protected override async Task InitializeAsyncInternal()
      {
         await FailOperationsAsync();
         await _connection.DisposeAsync();
      }

      [XF] public async Task the_read_fails_with_the_failure() => (await InvokingAsync(() => _read).Must().ThrowAsync<IOException>()).Which.Must().Be(_failure);
      [XF] public async Task the_write_fails_with_the_failure() => (await InvokingAsync(() => _write).Must().ThrowAsync<IOException>()).Which.Must().Be(_failure);
   }

   public class once_the_server_has_cancelled_them : When_a_read_and_a_write_fail_on_the_servers_end_of_a_connection
   {
      protected override async Task InitializeAsyncInternal()
      {
         await _serverStops.CancelAsync();
         await FailOperationsAsync();
      }

      [XF] public async Task the_read_fails_as_cancelled_by_the_servers_token() => (await InvokingAsync(() => _read).Must().ThrowAsync<OperationCanceledException>()).Which.CancellationToken.Must().Be(_serverStops.Token);
      [XF] public async Task the_write_fails_as_cancelled_by_the_servers_token() => (await InvokingAsync(() => _write).Must().ThrowAsync<OperationCanceledException>()).Which.CancellationToken.Must().Be(_serverStops.Token);
      [XF] public async Task the_reads_cancellation_wraps_the_failure() => (await InvokingAsync(() => _read).Must().ThrowAsync<OperationCanceledException>()).Which.InnerException.Must().Be(_failure);
      [XF] public async Task the_writes_cancellation_wraps_the_failure() => (await InvokingAsync(() => _write).Must().ThrowAsync<OperationCanceledException>()).Which.InnerException.Must().Be(_failure);
   }

   public class once_the_server_has_closed_the_connection : When_a_read_and_a_write_fail_on_the_servers_end_of_a_connection
   {
      protected override async Task InitializeAsyncInternal()
      {
         await _connection.DisposeAsync();
         await FailOperationsAsync();
      }

      [XF] public async Task the_read_fails_with_a_ServerClosedConnectionException_that_wraps_the_failure() => (await InvokingAsync(() => _read).Must().ThrowAsync<ServerClosedConnectionException>()).Which.InnerException.Must().Be(_failure);
      [XF] public async Task the_write_fails_with_a_ServerClosedConnectionException_that_wraps_the_failure() => (await InvokingAsync(() => _write).Must().ThrowAsync<ServerClosedConnectionException>()).Which.InnerException.Must().Be(_failure);
   }

   ///<summary>A transport's stream, on which every read and write waits until the specification fails it.</summary>
   sealed class PendingOperationsStream : MemoryStream
   {
      readonly TaskCompletionSource _failure = new(TaskCreationOptions.RunContinuationsAsynchronously);

      internal void FailPendingOperations(Exception failure) => _failure.SetException(failure);

      public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
      {
         await _failure.Task;
         return 0;
      }

      public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => await _failure.Task;
   }
}
