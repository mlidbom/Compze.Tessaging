using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting.SameMachine;
using Compze.Tests.Infrastructure.Clock;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.UnitOfWork;

namespace Compze.Tessaging.IntegrationSpecifications.ProcessHandover;

sealed class VocabEndpointInstance : IAsyncDisposable
{
   readonly VocabEndpoint _declaration;
   readonly SharedVocab _vocab;
   int _handoverRequestCount;

   internal VocabEndpointInstance(IDependencyInjectionContainer root, SharedVocab vocab, WaitTimeout? handoverTimeout, bool registerCallbackWithoutHandover = false, InterprocessEndpointRegistry? registry = null)
   {
      _vocab = vocab;
      var registerHandoverCallback = handoverTimeout != null || registerCallbackWithoutHandover;
      _declaration = new VocabEndpoint(vocab, handoverTimeout, ContainerDisposalGate, AppendAttemptGate, () => FailAllAppendAttempts, () => ClaimAppendNumbers, ClaimCallbackGate, MeaningTueryGate, () => MeaningTueryEnded.TrySetResult(),
                                     registerHandoverCallback ? RunHandoverRequestCallbackAsync : null, Clock);
      Endpoint = _declaration.Build(root.CreateCloneContainerBuilder(), new Environment(registry));
   }

   internal ExactlyOnceEndpoint Endpoint { get; }

   internal RunningFakeTimeProvider Clock { get; } = new();

   internal Func<CancellationToken, Task> HandoverRequestCallback { get; set; } = _ => Task.CompletedTask;

   internal int HandoverRequestCount => Volatile.Read(ref _handoverRequestCount);

   Task RunHandoverRequestCallbackAsync(IRootResolver resolver, CancellationToken cancellationToken)
   {
      Interlocked.Increment(ref _handoverRequestCount);
      return HandoverRequestCallback(cancellationToken);
   }

   internal IThreadGate ContainerDisposalGate { get; } = IThreadGate.NewOpen(WaitTimeout.Seconds(60), "vocab storage endpoint container disposal");

   internal IThreadGate AppendAttemptGate { get; } = IThreadGate.NewOpen(WaitTimeout.Seconds(30), "append handling attempts");

   internal IThreadGate ClaimCallbackGate { get; } = IThreadGate.NewOpen(WaitTimeout.Seconds(30), "vocab storage endpoint claim callback");

   internal IThreadGate MeaningTueryGate { get; } = IThreadGate.NewOpen(WaitTimeout.Seconds(60), "handling of a tuery for the vocab's meaning");

   internal TaskCompletionSource MeaningTueryEnded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

   internal bool FailAllAppendAttempts { get; set; }

   internal IReadOnlyList<int> ClaimAppendNumbers { get; set; } = [];

   internal string? MeaningAtClaim => _declaration.MeaningAtClaim;

   internal void ChangeMeaning(string meaning, Action onPrepare) =>
      Endpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
      {
         _vocab.ChangeMeaning(meaning, unitOfWork);
         unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new VocabMeaningChanged());
         new VolatileLambdaTransactionParticipant(onPrepare: onPrepare).EnsureEnlistedInAnyAmbientTransaction();
      });

   internal Task SendAppendTommandsToSelfAsync(IReadOnlyList<int> numbers) => VocabEndpoint.SendAppendTommandsToSelfAsync(Endpoint.ServiceLocator, numbers);

   public async ValueTask DisposeAsync()
   {
      try
      {
         await Endpoint.DisposeAsync();
      }
      finally
      {
         Clock.Dispose();
      }
   }

   sealed class Environment(InterprocessEndpointRegistry? endpointRegistry) : IEndpointEnvironment
   {
      readonly InterprocessEndpointRegistry? _registry = endpointRegistry;

      public void Configure(EndpointBuilder builder)
      {
         builder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());
         if(_registry is {} registry) builder.ParticipateIn(registry);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder builder) =>
         builder.ConfigurePersistence(registrar => registrar.RegisterMatrixEndpointPersistence(builder.Configuration.Id.ToString()));
   }
}
