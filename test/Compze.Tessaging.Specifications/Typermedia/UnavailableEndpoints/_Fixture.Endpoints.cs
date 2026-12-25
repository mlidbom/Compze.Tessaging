using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia.EndpointAddressed;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.Matrix;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

sealed class ServerDeclaration(TimeProvider clock) : BestEffortEndpointDeclaration<ServerDeclaration>, IEndpointIdentity
{
   readonly TimeProvider _clock = clock;

   public static string Name => "Server";
   public static EndpointId Id { get; } = new(Guid.Parse("2f1c7b0e-6d94-4a3b-8e57-c0a9d1f4e628"));

   readonly ConcurrentQueue<string> _executed = new();

   internal IReadOnlyList<string> Executed => [.._executed];

   internal TaskCompletionSource GreetingStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
   internal TaskCompletionSource GreetingRelease { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

   int _greetingExecutions;
   internal int GreetingExecutions => Volatile.Read(ref _greetingExecutions);

   internal Exception? HandlerFailure { get; set; }

   protected override void RegisterComponents(IComponentRegistrar registrar)
   {
      registrar.RequireTessagingSpecificationTypeMappings();
      registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
   }

   protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
      .ForTuery((LateEndpointTuery _) => new TueryResult())
      .ForTuery((NumberTuery _) => Record(nameof(NumberTuery), new NumberResource { Value = 1 }))
      .ForTuery((GetDocumentTuery tuery) => Record(nameof(GetDocumentTuery), new DocumentResource(Id, Name, tuery.Path)))
      .ForTuery(async (GreetingTuery tuery) =>
       {
          Interlocked.Increment(ref _greetingExecutions);
          GreetingStarted.TrySetResult();
          await GreetingRelease.Task;
          return new Greeting { Message = tuery.Name };
       });

   protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) => handle
      .ForTommand((RecordNumberTommand tommand) => Record(nameof(RecordNumberTommand), new NumberResource { Value = tommand.Number }))
      .ForTommand((RecordNumberVoidTommand _) => { Record(nameof(RecordNumberVoidTommand), new NumberResource()); });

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

   ServerInstance(TimeProvider clock)
   {
      _declaration = new ServerDeclaration(clock);
      Endpoint = _declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
   }

   internal BestEffortEndpoint Endpoint { get; }
   internal IReadOnlyList<string> Executed => _declaration.Executed;
   internal int GreetingExecutions => _declaration.GreetingExecutions;
   internal Task GreetingStarted => _declaration.GreetingStarted.Task.WaitAsync(WaitTimeout);
   internal void ReleaseGreeting() => _declaration.GreetingRelease.TrySetResult();
   internal void FailHandlersWith(Exception failure) => _declaration.HandlerFailure = failure;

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
