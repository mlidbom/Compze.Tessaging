using System.Text.Json;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.Specifications.FramedConnections;

public abstract class GreeterEndpointSpecification : UniversalTestBase
{
   readonly TestingEndpointHost _host = MatrixEndpointHost.Create();
   readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(15));
   readonly Greeter _greeter;
   string _greetingTueryTypeId = null!;

   protected const string HeldName = "held";

   protected GreeterEndpointSpecification() => _greeter = new Greeter(Clock);

   protected RunningFakeTimeProvider Clock { get; } = new();

   protected BestEffortEndpoint Endpoint { get; private set; } = null!;

   protected Task HeldGreetingStarted => _greeter.HeldGreetingStarted.Task.WaitAsync(TimeoutToken);
   protected void ReleaseHeldGreeting() => _greeter.HeldGreetingReleased.TrySetResult();

   protected CancellationToken TimeoutToken => _timeout.Token;

   protected EndpointAddress EndpointAddress { get; private set; } = null!;

   protected override async Task InitializeAsyncInternal()
   {
      Endpoint = _host.RegisterEndpoint(_greeter);
      await _host.StartAsync();
      EndpointAddress = Endpoint.Address!;
      _greetingTueryTypeId = Endpoint.ServiceLocator.Resolve<ITypeMap>().GetId(typeof(GreetingTuery)).CanonicalString;
   }

   protected override async Task DisposeAsyncInternal()
   {
      ReleaseHeldGreeting();
      await _host.DisposeAsync();
      Clock.Dispose();
      _timeout.Dispose();
   }

   private protected async Task<(ulong Id, byte Outcome)> SendTueryAndReadOutcomeAsync(TestClientConnection connection)
   {
      await SendTueryAsync(connection, exchangeId: 1, name: "anyone");
      return await connection.ReadOutcomeAsync(TimeoutToken);
   }

   private protected async Task SendTueryAsync(TestClientConnection connection, ulong exchangeId, string name)
   {
      var tuery = JsonSerializer.Serialize(new GreetingTuery { Name = name });
      await connection.Stream.WriteAsync(FramedConnectionWire.EncodeTueryFrame(exchangeId, _greetingTueryTypeId, nameof(GreetingTuery), tuery), TimeoutToken);
   }

   sealed class Greeter(TimeProvider clock) : BestEffortEndpointDeclaration<Greeter>, IEndpointIdentity
   {
      readonly TimeProvider _clock = clock;
      internal TaskCompletionSource HeldGreetingStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
      internal TaskCompletionSource HeldGreetingReleased { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

      public static string Name => nameof(Greeter);
      public static EndpointId Id { get; } = new(Guid.Parse("5b0f7d0e-2c43-4c1a-9a57-3f1d6e8b4a92"));

      protected override void RegisterComponents(IComponentRegistrar registrar)
      {
         registrar.RequireTessagingSpecificationTypeMappings();
         registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
      }

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) =>
         handle.ForTuery(async (GreetingTuery tuery) =>
         {
            if(tuery.Name == HeldName)
            {
               HeldGreetingStarted.TrySetResult();
               await HeldGreetingReleased.Task;
            }
            return new Greeting { Message = tuery.Name };
         });
   }
}
