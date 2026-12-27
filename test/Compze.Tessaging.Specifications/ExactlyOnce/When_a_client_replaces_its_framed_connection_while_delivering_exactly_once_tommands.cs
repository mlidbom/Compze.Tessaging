using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.Specifications.FramedConnections;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.TypeIdentifiers;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public abstract class When_a_client_replaces_its_framed_connection_while_delivering_exactly_once_tommands() : ExactlyOnceSenderAndReceiverSpecification(receiverRetryPolicy: null)
{
   static readonly WaitTimeout HandlingTimeout = WaitTimeout.Seconds(30);

   readonly CancellationTokenSource _timeout = new();
   readonly Guid _clientInstance = Guid.NewGuid();
   readonly NumberedExactlyOnceTommand _firstTommand = new(1);
   readonly NumberedExactlyOnceTommand _secondTommand = new(2);
   readonly List<(ulong Id, byte Outcome)> _replacementConnectionOutcomes = [];
   TestClientConnection? _replacedConnection;
   TestClientConnection? _replacement;
   ExactlyOnceTommandFrames _frames = null!;

   protected CancellationToken TestTimeout => _timeout.Token;

   private protected abstract Task RespondToFirstTommandOnOriginalConnectionAsync(TestClientConnection connection);

   protected ReadOnlyMemory<byte> FirstTommandFrame => _frames.EncodeBatch(1, 1, 0, _firstTommand);

   protected override async Task InitializeAsyncInternal()
   {
      await StartHostAsync();
      _frames = new ExactlyOnceTommandFrames(Receiver.ServiceLocator.Resolve<ITypeMap>().GetId(typeof(NumberedExactlyOnceTommand)).CanonicalString);

      _timeout.CancelAfter(TimeSpan.FromSeconds(30));
      _replacedConnection = await TestClientConnection.OpenAsync(Receiver.Address!, TestTimeout);
      await _replacedConnection.IntroduceAndAwaitAcceptanceAsync(_clientInstance, connectionNumber: 1, TestTimeout);
      await RespondToFirstTommandOnOriginalConnectionAsync(_replacedConnection);

      _replacement = await TestClientConnection.OpenAsync(Receiver.Address!, TestTimeout);
      await _replacement.IntroduceAndAwaitAcceptanceAsync(_clientInstance, connectionNumber: 2, TestTimeout);
      await _replacement.Stream.WriteAsync(FirstTommandFrame, TestTimeout);
      _replacementConnectionOutcomes.Add(await _replacement.ReadOutcomeAsync(TestTimeout));
      await _replacement.Stream.WriteAsync(_frames.EncodeBatch(2, 2, 1, _secondTommand), TestTimeout);
      _replacementConnectionOutcomes.Add(await _replacement.ReadOutcomeAsync(TestTimeout));

      //The receiver handles its exactly-once tessages in the order in which it admitted them. So if it had admitted the first
      //tommand twice, it would have handled it twice before the second.
      await HandledGate.AwaitPassedThroughCountEqualToAsync(2, timeout: HandlingTimeout);
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(_replacement != null) await _replacement.DisposeAsync();
      if(_replacedConnection != null) await _replacedConnection.DisposeAsync();
      await base.DisposeAsyncInternal();
      _timeout.Dispose();
   }

   public class after_the_receiver_handled_the_first_tommand_and_the_client_never_read_its_acknowledgement : When_a_client_replaces_its_framed_connection_while_delivering_exactly_once_tommands
   {
      private protected override async Task RespondToFirstTommandOnOriginalConnectionAsync(TestClientConnection connection)
      {
         await connection.Stream.WriteAsync(FirstTommandFrame, TestTimeout);
         await HandledGate.AwaitPassedThroughCountEqualToAsync(1, timeout: HandlingTimeout);
      }

      [PCT] public void the_receiver_acknowledges_the_first_tommand_sent_again_and_then_the_second() =>
         _replacementConnectionOutcomes.Must().SequenceEqual([(1UL, FramedConnectionWire.Success), (2UL, FramedConnectionWire.Success)]);

      [PCT] public void the_receiver_handles_each_tommand_once_in_order() => HandledTommandNumbers.Must().SequenceEqual([1, 2]);
   }

   public class after_the_client_wrote_only_half_of_the_first_tommands_frame : When_a_client_replaces_its_framed_connection_while_delivering_exactly_once_tommands
   {
      private protected override async Task RespondToFirstTommandOnOriginalConnectionAsync(TestClientConnection connection) =>
         await connection.Stream.WriteAsync(FirstTommandFrame[..(FirstTommandFrame.Length / 2)], TestTimeout);

      [PCT] public void the_receiver_acknowledges_the_first_tommand_and_then_the_second() =>
         _replacementConnectionOutcomes.Must().SequenceEqual([(1UL, FramedConnectionWire.Success), (2UL, FramedConnectionWire.Success)]);

      [PCT] public void the_receiver_handles_each_tommand_once_in_order() => HandledTommandNumbers.Must().SequenceEqual([1, 2]);
   }
}
