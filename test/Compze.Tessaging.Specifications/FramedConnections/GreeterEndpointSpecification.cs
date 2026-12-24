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

///<summary>A running endpoint that responds to each <see cref="GreetingTuery"/> with the name it carries, to one that carries<br/>
/// <see cref="HeldName"/> only once <see cref="ReleaseHeldGreeting"/> lets it, for specifications<br/>
/// of the connections that clients open to it, whether real clients or clients played by hand<br/>
/// (<see cref="TestClientConnection"/>).</summary>
public abstract class GreeterEndpointSpecification : UniversalTestBase
{
   readonly TestingEndpointHost _host = MatrixEndpointHost.Create();
   readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(15));
   readonly Greeter _greeter;
   string _greetingTueryTypeId = null!;

   protected const string HeldName = "held";

   protected GreeterEndpointSpecification() => _greeter = new Greeter(Clock);

   ///<summary>The endpoint's clock, which follows real time and can be advanced.</summary>
   protected RunningFakeTimeProvider Clock { get; } = new();

   protected BestEffortEndpoint Endpoint { get; private set; } = null!;

   ///<summary>Completes once the handler of a tuery that carries <see cref="HeldName"/> runs.</summary>
   protected Task HeldGreetingBegun => _greeter.HeldGreetingBegun.Task.WaitAsync(TimeoutToken);
   protected void ReleaseHeldGreeting() => _greeter.HeldGreetingReleased.TrySetResult();

   ///<summary>Cancelled once the specification has run for 15 seconds: what it waits for on the wire has not come.</summary>
   protected CancellationToken TimeoutToken => _timeout.Token;

   ///<summary>Where the endpoint listens.</summary>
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

   ///<summary>Sends a <see cref="GreetingTuery"/> as exchange 1 of <paramref name="connection"/>, and returns the id and<br/>
   /// the outcome of the response the endpoint sends back.</summary>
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
      internal TaskCompletionSource HeldGreetingBegun { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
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
               HeldGreetingBegun.TrySetResult();
               await HeldGreetingReleased.Task;
            }
            return new Greeting { Message = tuery.Name };
         });
   }
}
