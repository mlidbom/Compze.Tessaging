using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.UnitOfWork;

namespace Compze.Tessaging.IntegrationSpecifications.ProcessHandover;

sealed class VocabEndpoint : ExactlyOnceEndpointDeclaration<VocabEndpoint>, IEndpointIdentity
{
   readonly SharedVocab _vocab;
   readonly WaitTimeout? _handoverTimeout;
   readonly IThreadGate _containerDisposalGate;
   readonly IThreadGate _appendAttemptGate;
   readonly Func<bool> _shouldFailAppend;
   readonly Func<IReadOnlyList<int>> _getClaimAppendNumbers;
   readonly IThreadGate _claimCallbackGate;
   readonly IThreadGate _meaningTueryGate;
   readonly Action _onMeaningTueryEnded;
   readonly Func<IRootResolver, CancellationToken, Task>? _handoverRequestCallback;
   readonly TimeProvider _clock;

   internal VocabEndpoint(SharedVocab vocab, WaitTimeout? handoverTimeout, IThreadGate containerDisposalGate, IThreadGate appendAttemptGate, Func<bool> shouldFailAppend, Func<IReadOnlyList<int>> getClaimAppendNumbers, IThreadGate claimCallbackGate, IThreadGate meaningTueryGate, Action onMeaningTueryEnded, Func<IRootResolver, CancellationToken, Task>? handoverRequestCallback, TimeProvider clock)
   {
      _vocab = vocab;
      _handoverTimeout = handoverTimeout;
      _containerDisposalGate = containerDisposalGate;
      _appendAttemptGate = appendAttemptGate;
      _shouldFailAppend = shouldFailAppend;
      _getClaimAppendNumbers = getClaimAppendNumbers;
      _claimCallbackGate = claimCallbackGate;
      _meaningTueryGate = meaningTueryGate;
      _onMeaningTueryEnded = onMeaningTueryEnded;
      _handoverRequestCallback = handoverRequestCallback;
      _clock = clock;
   }

   public static string Name => nameof(VocabEndpoint);
   public static EndpointId Id { get; } = new(Guid.Parse("4285779B-ADBE-4748-9E4F-AF2EE389D768"));

   internal string? MeaningAtClaim { get; private set; }

   protected override void RegisterComponents(IComponentRegistrar registrar) =>
      registrar.RequireIntegrationSpecificationTypeMappings()
               .Register(Singleton.For<GatedDisposable>().CreatedBy(() => new GatedDisposable(_containerDisposalGate)));

   protected override void RegisterDeferredTommandHandlers(IDeferredTommandHandlerRegistrar handle) => handle
      .ForTommand<AppendMeaningTommand>(async (tommand, unitOfWork) =>
      {
         await _appendAttemptGate.AwaitPassThroughAsync();
         if(_shouldFailAppend()) throw new InvalidOperationException($"This instance fails every handling attempt to append {tommand.Number} to the meaning.");
         _vocab.AppendToMeaning(tommand.Number, unitOfWork);
      });

   protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) =>
      handle.ForTuery<VocabMeaningTuery, VocabMeaningResource>(async (_, _, cancellationToken) =>
      {
         try
         {
            await _meaningTueryGate.AwaitPassThroughAsync(cancellationToken);
            return new VocabMeaningResource(_vocab.Meaning);
         }
         finally
         {
            _onMeaningTueryEnded();
         }
      });

   protected override void Declare(ExactlyOnceEndpointBuilder endpoint)
   {
      endpoint.Registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
      if(_handoverTimeout is {} handoverTimeout) endpoint.EnableProcessHandover(handoverTimeout);
      if(_handoverRequestCallback is {} handoverRequestCallback) endpoint.OnHandoverRequested(handoverRequestCallback);
      endpoint.OnClaimed(async (resolver, cancellationToken) =>
      {
         resolver.Resolve<GatedDisposable>(); //The container disposes only the components that it has created.
         MeaningAtClaim = _vocab.Meaning;

         if(_getClaimAppendNumbers() is [_, ..] numbers) await SendAppendTommandsToSelfAsync(resolver, numbers);
         await _claimCallbackGate.AwaitPassThroughAsync(cancellationToken);
      });
   }

   internal static Task SendAppendTommandsToSelfAsync(IRootResolver resolver, IReadOnlyList<int> numbers) =>
      resolver.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         var sender = unitOfWork.Resolve<IUnitOfWorkTommandSender>();
         foreach(var number in numbers) await sender.SendAsync(new AppendMeaningTommand(number));
      });
}

sealed class GatedDisposable(IThreadGate gate) : IDisposable
{
   readonly IThreadGate _gate = gate;

   public void Dispose() => _gate.AwaitPassThrough();
}

sealed class AppendMeaningTommand(int number) : Remotable.ExactlyOnce.Tommand
{
   public int Number { get; } = number;
}

sealed class VocabMeaningTuery : Remotable.NonTransactional.Tueries.Tuery<VocabMeaningResource>;

sealed class VocabMeaningResource(string meaning)
{
   public string Meaning { get; private set; } = meaning;
}
