using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia.EndpointAddressed;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.Matrix;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

sealed class HeldExecution
{
   static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

   readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

   ///<summary>What the handler throws as soon as its token is cancelled. If null, the handler ignores the cancellation.</summary>
   internal Func<CancellationToken, Exception>? CreateCancellationException { get; set; }

   internal Task Started => _started.Task.WaitAsync(WaitTimeout);
   internal Task Cancelled => _cancelled.Task.WaitAsync(WaitTimeout);
   internal bool IsCancelled => _cancelled.Task.IsCompleted;
   internal void Release() => _release.TrySetResult();

   internal async Task AwaitReleaseAsync(CancellationToken cancellationToken)
   {
      await using var cancellationRegistration = cancellationToken.Register(() => _cancelled.TrySetResult());
      _started.TrySetResult();
      await (CreateCancellationException == null ? _release.Task : Task.WhenAny(_release.Task, _cancelled.Task));
      if(cancellationToken.IsCancellationRequested && CreateCancellationException is {} createException) throw createException(cancellationToken);
   }
}

sealed class ServerDeclaration(TimeProvider clock, IEndpointAddressAnnouncer? announcer = null) : BestEffortEndpointDeclaration<ServerDeclaration>, IEndpointIdentity
{
   readonly TimeProvider _clock = clock;
   readonly IEndpointAddressAnnouncer? _announcer = announcer;

   public static string Name => "Server";
   public static EndpointId Id { get; } = new(Guid.Parse("2f1c7b0e-6d94-4a3b-8e57-c0a9d1f4e628"));

   readonly ConcurrentQueue<string> _executed = new();

   internal IReadOnlyList<string> Executed => [.._executed];

   internal HeldExecution Greeting { get; } = new();

   ///<summary>Holds the handlers of the tommands, and of <see cref="UnreliableTuery"/> and <see cref="LoopbackTuery"/>.<br/>
   /// If null, these handlers end at once.</summary>
   internal HeldExecution? OtherCall { get; set; }

   int _greetingExecutions;
   internal int GreetingExecutions => Volatile.Read(ref _greetingExecutions);

   internal Exception? HandlerFailure { get; set; }

   protected override void RegisterComponents(IComponentRegistrar registrar)
   {
      registrar.RequireTessagingSpecificationTypeMappings();
      registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
   }

   protected override void Declare(BestEffortEndpointBuilder endpoint)
   {
      if(_announcer != null) endpoint.AnnounceAddressTo(_announcer);
   }

   protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
      .ForTuery((LateEndpointTuery _) => new TueryResult())
      .ForTuery((NumberTuery _) => Record(nameof(NumberTuery), new NumberResource { Value = 1 }))
      .ForTuery((GetDocumentTuery tuery) => Record(nameof(GetDocumentTuery), new DocumentResource(Id, Name, tuery.Path)))
      .ForTuery<GreetingTuery, Greeting>(async (tuery, _, cancellationToken) =>
       {
          Interlocked.Increment(ref _greetingExecutions);
          await Greeting.AwaitReleaseAsync(cancellationToken);
          return new Greeting { Message = tuery.Name };
       })
      .ForTuery<UnreliableTuery, UnreliableResult>(async (_, _, cancellationToken) =>
       {
          await AwaitOtherCallReleaseAsync(cancellationToken);
          return new UnreliableResult { SerializationFailure = new InvalidOperationException("The result cannot be serialized.") };
       })
      .ForTuery<LoopbackTuery, TueryResult>(async (_, _, cancellationToken) =>
       {
          await AwaitOtherCallReleaseAsync(cancellationToken);
          return Record(nameof(LoopbackTuery), new TueryResult());
       });

   protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) => handle
      .ForTommand<RecordNumberTommand, NumberResource>(async (tommand, _, cancellationToken) =>
       {
          await AwaitOtherCallReleaseAsync(cancellationToken);
          return Record(nameof(RecordNumberTommand), new NumberResource { Value = tommand.Number });
       })
      .ForTommand<RecordNumberVoidTommand>(async (_, _, cancellationToken) =>
       {
          await AwaitOtherCallReleaseAsync(cancellationToken);
          Record(nameof(RecordNumberVoidTommand), new NumberResource());
       });

   protected override void RegisterNonTransactionalTypermediaTommandHandlers(INonTransactionalTypermediaTommandHandlerRegistrar handle) => handle
      .ForTommand<ExternalActionTommand, ExternalActionResult>(async (tommand, _, cancellationToken) =>
       {
          await AwaitOtherCallReleaseAsync(cancellationToken);
          return Record(nameof(ExternalActionTommand), new ExternalActionResult { Action = tommand.Action });
       });

   Task AwaitOtherCallReleaseAsync(CancellationToken cancellationToken) => OtherCall?.AwaitReleaseAsync(cancellationToken) ?? Task.CompletedTask;

   TResult Record<TResult>(string tessageType, TResult result)
   {
      _executed.Enqueue(tessageType);
      return HandlerFailure == null ? result : throw HandlerFailure;
   }
}

sealed class OtherServerDeclaration : BestEffortEndpointDeclaration<OtherServerDeclaration>, IEndpointIdentity
{
   public static string Name => "OtherServer";
   public static EndpointId Id { get; } = new(Guid.Parse("b85e2d43-07fa-4c16-9b3d-51e6c7a08f92"));

   int _executed;
   internal int Executed => Volatile.Read(ref _executed);

   protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();

   protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
      .ForTuery((SecondEndpointOnlyTuery _) => new TueryResult())
      .ForTuery((NumberTuery _) =>
       {
          Interlocked.Increment(ref _executed);
          return new NumberResource { Value = 2 };
       })
      .ForTuery((GetDocumentTuery tuery) =>
       {
          Interlocked.Increment(ref _executed);
          return new DocumentResource(Id, Name, tuery.Path);
       });
}

sealed class ServerInstance : IAsyncDisposable
{
   static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

   readonly ServerDeclaration _declaration;
   ExternalCall? _admittedCall;
   Task _stopTask = Task.CompletedTask;

   internal ServerInstance(TimeProvider clock, IEndpointRegistry? registry = null, IEndpointAddressAnnouncer? announcer = null)
   {
      _declaration = new ServerDeclaration(clock, announcer);
      Endpoint = _declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), registry == null ? new DiscoveryEnvironment() : new DiscoveryEnvironment(registry));
   }

   internal BestEffortEndpoint Endpoint { get; }
   internal IReadOnlyList<string> Executed => _declaration.Executed;
   internal int GreetingExecutions => _declaration.GreetingExecutions;
   internal HeldExecution Greeting => _declaration.Greeting;
   internal Task GreetingStarted => Greeting.Started;
   internal void ReleaseGreeting() => Greeting.Release();
   internal void FailHandlersWith(Exception failure) => _declaration.HandlerFailure = failure;

   internal HeldExecution HoldOtherCall() => _declaration.OtherCall = new HeldExecution { CreateCancellationException = it => new OperationCanceledException(it) };

   internal static async Task<ServerInstance> StartAsync(TimeProvider? clock = null)
   {
      var instance = new ServerInstance(clock ?? TimeProvider.System);
      await instance.Endpoint.StartAsync();
      return instance;
   }

   internal async Task StartStoppingAsync()
   {
      _admittedCall = ExternalCall.Start(Endpoint, navigator => navigator.GetAsync(new GreetingTuery { Name = "admitted before the stop" }));
      await GreetingStarted;
      _stopTask = Endpoint.StopAsync();
   }

   internal async Task CompleteStopAsync()
   {
      ReleaseGreeting();
      if(_admittedCall != null) await _admittedCall.Outcome.WaitAsync(WaitTimeout);
      await _stopTask.WaitAsync(WaitTimeout);
   }

   public async ValueTask DisposeAsync()
   {
      ReleaseGreeting();
      _declaration.OtherCall?.Release();
      if(_admittedCall != null) await _admittedCall.DisposeAsync();
      await Endpoint.DisposeAsync();
   }
}

sealed class CallerDeclaration(TimeProvider clock) : BestEffortEndpointDeclaration<CallerDeclaration>, IEndpointIdentity
{
   public static string Name => "Caller";
   public static EndpointId Id { get; } = new(Guid.Parse("9e40d7a5-13cb-4f68-b2e1-7a5c08d6f3b4"));

   readonly TimeProvider _clock = clock;

   internal TaskCompletionSource HandlerStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
   internal TaskCompletionSource ServerCallAllowed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

   internal TaskCompletionSource ServerCallStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

   protected override TimeSpan? HandlerAvailabilityTimeout => Caller.HandlerTimeout;

   protected override void RegisterComponents(IComponentRegistrar registrar)
   {
      registrar.RequireTessagingSpecificationTypeMappings();
      registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
   }

   protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) =>
      handle.ForTuery(async (AddTuery _, IScopeResolver scope) =>
      {
         HandlerStarted.TrySetResult();
         await ServerCallAllowed.Task;
         var serverCall = scope.Resolve<IRemotableTypermediaNavigator>().GetAsync(new NumberTuery());
         ServerCallStarted.TrySetResult();
         return await serverCall;
      });
}
