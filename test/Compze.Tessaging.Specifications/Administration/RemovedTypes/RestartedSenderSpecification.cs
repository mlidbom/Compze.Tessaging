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

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

using ArchiveBookTommand = Library.ArchiveTommand<Library.Book>;

public abstract partial class RestartedSenderSpecification : RestartedHostSpecification
{
   const string SenderDatabaseName = nameof(SenderDatabaseName);
   static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

   readonly RunningFakeTimeProvider _senderClock = new();
   ExactlyOnceEndpoint? _sender;

   protected ExactlyOnceEndpoint Sender => _sender._assert().NotNull();
   protected ReceivingEndpoint Receiver { get; } = new(ReceiverDeclaration.Id, (host, receiver) => host.RegisterEndpoint(new ReceiverDeclaration(receiver), CreateEnvironmentSharingSenderDatabase(host)));
   protected ReceivingEndpoint OtherReceiver { get; } = new(OtherReceiverDeclaration.Id, (host, receiver) => host.RegisterEndpoint(new OtherReceiverDeclaration(receiver)));

   static NamedDomainDatabaseEnvironment CreateEnvironmentSharingSenderDatabase(TestingEndpointHost host) => new(host.Environment, SenderDatabaseName);

   protected async Task StartAsync(AvailableTypes senderTypes)
   {
      var host = await BuildNextHostAsync();
      _sender = host.RegisterEndpoint(new SenderDeclaration(senderTypes, _senderClock), CreateEnvironmentSharingSenderDatabase(host));
      Receiver.RegisterIn(host);
      OtherReceiver.RegisterIn(host);
      await host.StartAsync();
      await host.AwaitEndpointsHaveDiscoveredEachOtherAsync();
   }

   protected Task<RejectedStart> CaptureRejectedStartAsync(AvailableTypes senderTypes) => RejectedStart.CaptureAsync(() => StartAsync(senderTypes));

   protected IReservedDatabase Database => RootContainer.RootResolver.Resolve<IDbPool>().GetDatabase(SenderDatabaseName);

   protected Task AwaitDeliveriesRemainingAfterCleanupAsync(ReceivingEndpoint receiver, params IReadOnlyList<string> expected) => Database.AwaitDeliveriesRemainingAfterCleanupAsync(receiver.Id, _senderClock, expected);

   protected Task AwaitDeliveriesNumberedAsync(ReceivingEndpoint receiver) => Database.PollAwaitAsync(it => it.ReadDeliveriesTo(receiver.Id).All(delivery => char.IsAsciiDigit(delivery[0])));

   protected Task AwaitNoTessagesInFlightAsync() => Host.AwaitNoTessagesInFlightAsync(Timeout);

   protected async Task PublishAsync(params ITevent[] tevents)
   {
      foreach(var tevent in tevents) await Sender.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(tevent);
   }

   protected async Task SendAsync(IExactlyOnceTommand tommand) => await Sender.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(tommand);

   protected Task SendUnhandleableTommandToSenderAsync() => SendAsync(new ArchiveBookTommand { Contents = new Library.Book() });

   protected async Task ScheduleAsync(IExactlyOnceTevent tevent, int days) =>
      await Sender.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAtAsync(tevent, _senderClock.GetUtcNow().AddDays(days)));

   protected void AdvanceSenderClock(int days) => _senderClock.Advance(TimeSpan.FromDays(days));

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
         _senderClock.Dispose();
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

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappings(_types);

      protected override void RegisterDeferredTommandHandlers(IDeferredTommandHandlerRegistrar handle)
      {
         if(_types.HasFlag(AvailableTypes.Specifications)) handle.ForTommand<ArchiveBookTommand>((_, _) => throw new IntentionalHandlerFailureException(1, 1));
      }
   }
}
