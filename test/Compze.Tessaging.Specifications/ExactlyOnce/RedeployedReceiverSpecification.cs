using System.Threading.Channels;
using System.Transactions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public abstract class RedeployedReceiverSpecification : UniversalTestBase
{
   const string ReceiverName = "RedeployedReceiver";
   protected static EndpointId ReceiverId { get; } = new(Guid.Parse("b9e0f7a8-2b0c-4a8e-8f35-6a1d2c9e4b13"));
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

   private protected sealed class Sender(TimeProvider? clock = null) : ExactlyOnceEndpointDeclaration<Sender>, IEndpointIdentity
   {
      public static string Name => "SenderWhoseAnswerIsLost";
      public static EndpointId Id { get; } = new(Guid.Parse("4d9c4a1e-6c1f-4d4f-9b51-3f1c0f6a2e71"));

      readonly TimeProvider? _clock = clock;
      protected override void RegisterComponents(IComponentRegistrar registrar)
      {
         registrar.RequireTessagingSpecificationTypeMappings();
         if(_clock != null) registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
      }
   }

   private protected abstract class ReceiverDeclaration<TIdentity> : ExactlyOnceEndpointDeclaration<TIdentity> where TIdentity : IEndpointIdentity
   {
      readonly Channel<int> _commits = Channel.CreateUnbounded<int>();
      internal ChannelReader<int> Commits => _commits.Reader;
      internal Task<int> AwaitNextCommitAsync() => Commits.ReadAsync().AsTask().WaitAsync(TestTimeout);

      internal TimeProvider? Clock { get; init; }

      protected override void RegisterComponents(IComponentRegistrar registrar)
      {
         registrar.RequireTessagingSpecificationTypeMappings();
         if(Clock != null) registrar.Register(Singleton.For<TimeProvider>().Instance(Clock));
      }

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((AddTuery it) => new NumberResource { Value = it.Left + it.Right });
      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) =>
         handle.ForTommand((NumberedExactlyOnceTommand it, IUnitOfWorkResolver _) => RecordOnCommit(it.Number));
      protected void RecordOnCommit(int number) => Transaction.Current!.OnCommittedSuccessfully(() => _commits.Writer.TryWrite(number));
   }

   private protected sealed class SubscribedReceiver : ReceiverDeclaration<SubscribedReceiver>, IEndpointIdentity
   {
      public static string Name => ReceiverName;
      public static EndpointId Id => ReceiverId;
      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) =>
         handle.ForTevent((INumberTevent.Published it, IUnitOfWorkResolver _) => RecordOnCommit(it.Number));
   }

   private protected sealed class UnsubscribedReceiver : ReceiverDeclaration<UnsubscribedReceiver>, IEndpointIdentity
   {
      public static string Name => ReceiverName;
      public static EndpointId Id => ReceiverId;
   }
}
