using Compze.Internals.Contracts;
using Compze.Internals.Testing.Utilities.Awaiting;
using Compze.DbPool;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Specifications.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.AbstractionsOnlyTapi;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Specifications.Administration.GoneTypes;

using ArchiveBookTommand = Library.ArchiveTommand<Library.Book>;

public abstract partial class RestartedSenderSpecification : RestartedHostSpecification
{
   const string SendersDatabase = nameof(SendersDatabase);
   static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

   readonly RunningFakeTimeProvider _sendersClock = new();
   ExactlyOnceEndpoint? _sender;

   protected ExactlyOnceEndpoint Sender => _sender._assert().NotNull();
   protected ReceivingEndpoint Receiver { get; } = new(ReceiverDeclaration.Id, (host, receiver) => host.RegisterEndpoint(new ReceiverDeclaration(receiver), JoinSendersDatabaseIn(host)));
   protected ReceivingEndpoint OtherReceiver { get; } = new(OtherReceiverDeclaration.Id, (host, receiver) => host.RegisterEndpoint(new OtherReceiverDeclaration(receiver)));

   static NamedDomainDatabaseEnvironment JoinSendersDatabaseIn(TestingEndpointHost host) => new(host.Environment, SendersDatabase);

   protected async Task StartAsync(AvailableTypes sendersTypes)
   {
      var host = await BuildNextHostAsync();
      _sender = host.RegisterEndpoint(new SenderDeclaration(sendersTypes, _sendersClock), JoinSendersDatabaseIn(host));
      Receiver.RegisterIn(host);
      OtherReceiver.RegisterIn(host);
      await host.StartAsync();
      await host.AwaitEndpointsHaveDiscoveredEachOtherAsync();
   }

   protected Task<RejectedStart> StartRejectedAsync(AvailableTypes sendersTypes) => RejectedStart.CatchAsync(() => StartAsync(sendersTypes));

   protected IReservedDatabase Database => RootContainer.RootResolver.Resolve<IDbPool>().GetDatabase(SendersDatabase);

   protected Task AwaitOutboxCleanupLeavingAsync(ReceivingEndpoint receiver, params IReadOnlyList<string> expected) => Database.AwaitCleanupLeavingAsync(receiver.Id, _sendersClock, expected);

   protected Task AwaitNumberedAsync(ReceivingEndpoint receiver) => Database.PollAwaitAsync(it => it.ReadDeliveriesTo(receiver.Id).All(delivery => char.IsAsciiDigit(delivery[0])));

   protected Task AwaitNoTessagesInFlightAsync() => Host.AwaitNoTessagesInFlightAsync(Timeout);

   protected async Task PublishAsync(params ITevent[] tevents)
   {
      foreach(var tevent in tevents) await Sender.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(tevent);
   }

   protected async Task SendAsync(IExactlyOnceTommand tommand) => await Sender.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(tommand);

   protected Task SendUnhandleableTommandToSenderAsync() => SendAsync(new ArchiveBookTommand { Contents = new Library.Book() });

   protected async Task ScheduleAsync(IExactlyOnceTevent tevent, int days) =>
      await Sender.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAtAsync(tevent, _sendersClock.GetUtcNow().AddDays(days)));

   protected void AdvanceSendersClock(int days) => _sendersClock.Advance(TimeSpan.FromDays(days));

   protected static NumberedExactlyOnceTevent Number(int number) => new(number);
   protected static GuestArrived Guest(string name) => new() { Name = name };

   protected override async Task DisposeAsyncInternal()
   {
      try
      {
         await base.DisposeAsyncInternal();
      }
      finally
      {
         _sendersClock.Dispose();
      }
   }

   sealed class SenderDeclaration(AvailableTypes types, TimeProvider clock) : ExactlyOnceEndpointDeclaration<SenderDeclaration>, IEndpointIdentity
   {
      public static string Name => "RestartedSender";
      public static EndpointId Id { get; } = new(Guid.Parse("c1f7a0e2-83d5-4b0e-9d57-6a4b1f2c8e30"));

      readonly AvailableTypes _types = types;
      readonly TimeProvider _clock = clock;

      protected override RetryPolicy RetryPolicy => RetryPolicy.RetryForever;

      protected override void Declare(ExactlyOnceEndpointBuilder endpoint)
      {
         endpoint.Registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
         base.Declare(endpoint);
      }

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappingsOf(_types);

      protected override void RegisterDeferredTommandHandlers(IDeferredTommandHandlerRegistrar handle)
      {
         if(_types.HasFlag(AvailableTypes.Specifications)) handle.ForTommand<ArchiveBookTommand>((_, _) => throw new IntentionalHandlerFailureException(1, 1));
      }
   }
}
