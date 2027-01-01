using Compze.DependencyInjection;
using Compze.Internals.Testing.Utilities.Awaiting;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Threading;
using Compze.Threading.Testing;

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle;

///<summary>Declares an endpoint whose start waits at a closed gate once it has claimed the endpoint, even if its token is cancelled.</summary>
sealed class HeldStartDeclaration : ExactlyOnceEndpointDeclaration<HeldStartDeclaration>, IEndpointIdentity
{
   static readonly WaitTimeout GateTimeout = WaitTimeout.Seconds(30);

   readonly TimeProvider _clock;
   readonly IThreadGate _startGate = IThreadGate.NewClosed(GateTimeout, "the start, once it has claimed the endpoint");
   CancellationToken _startupToken;

   internal HeldStartDeclaration(TimeProvider clock) => _clock = clock;

   public static string Name => nameof(HeldStartDeclaration);
   public static EndpointId Id { get; } = new(Guid.Parse("e7c0b5a2-48d1-4f39-9a6e-2d83f1c7b054"));

   internal void ReleaseStart() => _startGate.Open();

   internal Task AwaitStartHeldAsync() => _startGate.AwaitQueueLengthEqualToAsync(1);

   ///<summary>Completes when the start has ended its work, whether or not <see cref="IEndpoint.StartAsync"/> has returned. Throws if<br/>
   /// the token that the start observes has been cancelled, because that interrupts the start before it ends.</summary>
   internal async Task AwaitStartWorkEndedWithoutInterruptionAsync()
   {
      _startupToken.IsCancellationRequested.Must().BeFalse();
      ReleaseStart();
      await this.PollAwaitAsync(it => it.HasStartDisposedItsTokenSource);
   }

   bool HasStartDisposedItsTokenSource
   {
      get
      {
         try
         {
            _ = _startupToken.WaitHandle;
            return false;
         }
         catch(ObjectDisposedException)
         {
            return true;
         }
      }
   }

   protected override void Declare(ExactlyOnceEndpointBuilder endpoint)
   {
      endpoint.Registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
      endpoint.EnableProcessHandover(WaitTimeout.Seconds(60));
      endpoint.OnClaimed(async (_, startupToken) =>
      {
         _startupToken = startupToken;
         await _startGate.AwaitPassThroughAsync(CancellationToken.None);
      });
   }
}
