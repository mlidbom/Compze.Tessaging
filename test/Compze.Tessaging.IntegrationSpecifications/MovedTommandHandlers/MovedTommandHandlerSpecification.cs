using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Clock;
using Compze.UnitOfWork;

namespace Compze.Tessaging.IntegrationSpecifications.MovedTommandHandlers;

public abstract partial class MovedTommandHandlerSpecification : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);
   static readonly TimeSpan SenderTimeout = TimeSpan.FromMinutes(7);

   readonly RunningFakeTimeProvider _senderClock = new();
   readonly TestingEndpointHost _host = MatrixEndpointHost.Create();
   ExactlyOnceEndpoint? _sender;

   protected MovedTommandHandlerSpecification()
   {
      Original = new HandlingEndpoint(this, OriginalHandlerDeclaration.Id, typeof(OriginalHandlerTuery), handling => new OriginalHandlerDeclaration(handling));
      Successor = new HandlingEndpoint(this, SuccessorDeclaration.Id, typeof(SuccessorTuery), handling => new SuccessorDeclaration(handling));
   }

   protected HandlingEndpoint Original { get; }
   protected HandlingEndpoint Successor { get; }
   protected ExactlyOnceEndpoint Sender => _sender!;

   protected override async Task DisposeAsyncInternal()
   {
      await _host.DisposeAsync();
      _senderClock.Dispose();
   }

   protected async Task StartSenderAsync()
   {
      _sender = _host.RegisterEndpoint(new SenderDeclaration(_senderClock));
      await _sender.StartAsync();
   }

   protected async Task AwaitSenderIsConnectedToAsync(params IReadOnlyList<HandlingEndpoint> endpoints)
   {
      foreach(var endpoint in endpoints) await Sender.AwaitReadinessAsync(ReadinessTypes.From(endpoint.ExclusiveTueryType)).WaitAsync(TestTimeout);
   }

   protected Task AwaitTommandReadinessAsync(TimeSpan? timeout = null) => Sender.AwaitReadinessAsync(ReadinessTypes.From(typeof(MovedTommand)), timeout: timeout);

   protected Task SendAsync(int number) => TommandSender.SendAsync(new MovedTommand(number)).WaitAsync(TestTimeout);

   protected Task<WaitingOperation> StartWaitingSendAsync(int number) => StartWaitingAsync(() => TommandSender.SendAsync(new MovedTommand(number)));
   protected Task<WaitingOperation> StartWaitingSynchronousSendAsync(int number) => StartWaitingAsync(() => Task.Run(() => TommandSender.Send(new MovedTommand(number))));
   protected Task<WaitingOperation> StartWaitingForTommandReadinessAsync() => StartWaitingAsync(() => AwaitTommandReadinessAsync());

   protected async Task<UncommittedSend> StartUnitOfWorkThatSendsAsync(int number)
   {
      var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var commitAllowed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var unitOfWork = Sender.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async it =>
      {
         await it.Resolve<IUnitOfWorkTommandSender>().SendAsync(new MovedTommand(number));
         sent.SetResult();
         await commitAllowed.Task;
      });
      await Task.WhenAny(sent.Task, unitOfWork).WaitAsync(TestTimeout);
      unitOfWork.IsCompleted.Must().BeFalse();
      return new UncommittedSend(unitOfWork, commitAllowed);
   }

   protected sealed class UncommittedSend(Task unitOfWork, TaskCompletionSource commitAllowed)
   {
      readonly Task _unitOfWork = unitOfWork;
      readonly TaskCompletionSource _commitAllowed = commitAllowed;

      internal async Task CommitAsync()
      {
         _commitAllowed.SetResult();
         await _unitOfWork.WaitAsync(TestTimeout);
      }
   }

   IIndependentTommandSender TommandSender => Sender.ServiceLocator.Resolve<IIndependentTommandSender>();

   async Task<WaitingOperation> StartWaitingAsync(Func<Task> start)
   {
      var waitStarted = _senderClock.AwaitTimerCreationAsync(it => it <= SenderTimeout && it > SenderTimeout - TimeSpan.FromMinutes(1));
      var operation = start();
      await Task.WhenAny(waitStarted, operation).WaitAsync(TestTimeout);
      operation.IsCompleted.Must().BeFalse();
      return new WaitingOperation(operation, _senderClock);
   }

   protected sealed class WaitingOperation(Task completion, RunningFakeTimeProvider clock)
   {
      readonly RunningFakeTimeProvider _clock = clock;

      internal Task Completion { get; } = completion.WaitAsync(TestTimeout);

      internal void ExpireTimeout() => _clock.Advance(SenderTimeout);
   }

   sealed class SenderDeclaration(TimeProvider clock) : ExactlyOnceEndpointDeclaration<SenderDeclaration>, IEndpointIdentity
   {
      readonly TimeProvider _clock = clock;

      public static string Name => "Sender";
      public static EndpointId Id { get; } = new(Guid.Parse("a5c0f3e1-7d28-4b96-8e14-90b7d2c6f358"));

      protected override TimeSpan? HandlerAvailabilityTimeout => SenderTimeout;

      protected override void RegisterComponents(IComponentRegistrar registrar)
      {
         registrar.RequireIntegrationSpecificationTypeMappings();
         registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
      }
   }
}
