using Compze.Internals.Logging;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._internal;
using Compze.Tessaging.Typermedia;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Routing;

sealed partial class EndpointDiscovery : IAsyncDisposable
{
   static readonly TimeSpan RegistryReadInterval = TimeSpan.FromSeconds(1);

   static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(15);

   readonly IEndpointRegistry _registry;
   readonly IReadOnlySet<EndpointAddress> _ignoredAddresses;
   readonly IEndpointInformationQueryTransport _transport;
   readonly ITypeMap _typeMap;
   readonly IDiscoveredEndpoints _endpoints;
   readonly TimeProvider _clock;
   readonly CancellationTokenSource _stopping = new();
   readonly OwnThread _loopThread = new("Compze.Tessaging endpoint discovery");
   readonly IMonitor _disposalLock = IMonitor.New();
   Task? _stopped;
   Task _loop = Task.CompletedTask;

   readonly Dictionary<EndpointAddress, Question> _questions = [];

   readonly HashSet<EndpointAddress> _recentlyAsked = [];

   readonly Dictionary<EndpointId, long> _lastQuestionsBeforeUse = [];
   long _lastQuestionNumber;

   readonly HashSet<EndpointAddress> _untriedAddresses = [];

   IReadOnlyDictionary<EndpointAddress, PeerExchangeFailedException> _failures = new Dictionary<EndpointAddress, PeerExchangeFailedException>();
   readonly IDeduplicatingFailureReporter<EndpointAddress> _failureReporter;

   internal EndpointDiscovery(IEndpointRegistry registry, IReadOnlySet<EndpointAddress> ignoredAddresses, IEndpointInformationQueryTransport transport, ITypeMap typeMap, IDiscoveredEndpoints endpoints, TimeProvider clock, ConnectionLog log)
   {
      _registry = registry;
      _ignoredAddresses = ignoredAddresses;
      _transport = transport;
      _typeMap = typeMap;
      _endpoints = endpoints;
      _clock = clock;
      _failureReporter = IDeduplicatingFailureReporter.New<EndpointAddress>(
         onFailure: (address, failure) => log.ReportFailure(this.Log(), failure, $"Connecting to registered endpoint address {address.Uri} failed. It is tried again every {RegistryReadInterval.TotalSeconds:0.#} s, and the log reports again only a failure that differs, and the connection that succeeds."),
         onRecovery: address => log.Report(this.Log(), $"Connecting to registered endpoint address {address.Uri} succeeds again."));
   }

   internal long LastQuestionNumber => Volatile.Read(ref _lastQuestionNumber);

   internal IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections =>
      Volatile.Read(ref _failures).ToDictionary(it => it.Key, it => it.Value.Cause);

   internal async Task ConnectToRegisteredEndpointsAsync(CancellationToken cancellationToken)
   {
      using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stopping.Token);
      await ReconcileAsync(stopping.Token).caf();
      _untriedAddresses.UnionWith(_questions.Keys);
      while(_untriedAddresses.Count > 0)
      {
         await _loopThread.SwitchToThread();
         AwaitRegistryChangeOrAnswer(stopping.Token);
         stopping.Token.ThrowIfCancellationRequested();
         await ReconcileAsync(stopping.Token).caf();
      }
   }

   internal void StartLoop(Action<Exception> onFailed) => _loop = SurfaceFailureAsync(RunLoopAsync, onFailed);

   internal void Start(Action onConnectedToRegisteredEndpoints, Action<Exception> onFailed) => _loop = SurfaceFailureAsync(async () =>
   {
      await _loopThread.SwitchToThread();
      await ConnectToRegisteredEndpointsAsync(_stopping.Token).caf();
      onConnectedToRegisteredEndpoints();
      await RunLoopAsync().caf();
   }, onFailed);

   async Task RunLoopAsync()
   {
      while(true)
      {
         await _loopThread.SwitchToThread();
         AwaitRegistryChangeOrAnswer(_stopping.Token);
         if(_stopping.IsCancellationRequested) return;
         //todo: Recording an advertisement in an exactly-once endpoint's database, and waiting for the send loops of a dropped connection, go on in
         //   the thread pool. So a synchronous call from an endpoint to one it hasn't discovered yet can still need a free pool thread, though the call
         //   itself waits without one. A client's never does. Accepted when synchronous calls were built, 2026-12-03: not designed.
         await ReconcileAsync(_stopping.Token).caf();
      }
   }

   async Task SurfaceFailureAsync(Func<Task> run, Action<Exception> onFailed)
   {
      try { await run().caf(); }
      catch(OperationCanceledException) when(_stopping.IsCancellationRequested) {}
#pragma warning disable CA1031 //The boundary where the loop's failure is surfaced: the router decides what it means.
      catch(Exception failure)
#pragma warning restore CA1031
      {
         onFailed(failure);
      }
   }

   public async ValueTask DisposeAsync()
   {
      await _disposalLock.Locked(() => _stopped ??= StopAsync()).caf();
      _loopThread.Dispose();
      _stopping.Dispose();
   }

   async Task StopAsync()
   {
      await _stopping.CancelAsync().caf();
      await _loop.caf();
      await Task.WhenAll(_questions.Values.Select(it => it.Ended)).caf();
   }

   void AwaitRegistryChangeOrAnswer(CancellationToken stopping)
   {
      using var wake = CancellationTokenSource.CreateLinkedTokenSource([stopping, .._questions.Values.Select(it => it.Answered)]);
      //todo: An address that is announced or retracted between ReconcileAsync's read of the registry and this wait is noticed only once RegistryReadInterval has
      //   passed, since our registries compare with what they list as the wait begins. To notice it at once, the wait must be given what was read last, which
      //   IEndpointRegistry.AwaitPossibleMembershipChange can't be, and an interface of our own registries, such as ICancellableEndpointRegistry, could.
      try { _registry.AwaitPossibleMembershipChange(RegistryReadInterval, wake.Token); }
      catch(OperationCanceledException) when(wake.IsCancellationRequested) {} //A registry that throws when its token is cancelled, rather than return, has been woken all the same.
      if(!_questions.Values.Any(it => it.IsAnswered)) _recentlyAsked.Clear();
   }

   async Task ReconcileAsync(CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var registeredAddresses = ReadRegisteredAddresses(cancellationToken);
      _untriedAddresses.IntersectWith(registeredAddresses);
      ForgetFailuresOfUnregistered(registeredAddresses);
      await _endpoints.DropUnregisteredAsync(registeredAddresses).caf();

      foreach(var question in _questions.Values.Where(it => it.IsAnswered).OrderBy(it => it.Number).ToList())
      {
         _questions.Remove(question.Address);
         if(registeredAddresses.Contains(question.Address)) await UseOutcomeAsync(question, cancellationToken).caf();
      }

      var candidates = registeredAddresses.Where(it => !_questions.ContainsKey(it) && !_recentlyAsked.Contains(it)).ToList();
      foreach(var address in _endpoints.SelectAddressesToAsk(candidates, failedAddresses: _failures.Keys.ToHashSet()))
      {
         _questions.Add(address, Ask(address));
         _recentlyAsked.Add(address);
      }
   }

   HashSet<EndpointAddress> ReadRegisteredAddresses(CancellationToken cancellationToken)
   {
      var addresses = _registry is ICancellableEndpointRegistry registry ? registry.ReadServerEndpointAddresses(cancellationToken) : _registry.ServerEndpointAddresses;
      return [..addresses.Where(it => !_ignoredAddresses.Contains(it))];
   }

   Question Ask(EndpointAddress address)
   {
      var number = _lastQuestionNumber + 1;
      Volatile.Write(ref _lastQuestionNumber, number);
      return Question.Ask(address, number, _transport, _typeMap, new RemoteCallBudget(new RemoteCallDeadline(AnswerTimeout, _clock), _clock), _stopping.Token);
   }

   async Task UseOutcomeAsync(Question question, CancellationToken cancellationToken)
   {
      if(!question.TryGetAnswer(out var answer, out var failure))
      {
         RecordFailure(question.Address, failure);
         return;
      }

      if(question.Number <= _lastQuestionsBeforeUse.GetValueOrDefault(answer.Endpoint.Id))
      {
         _questions.Add(question.Address, Ask(question.Address));
         return;
      }

      _lastQuestionsBeforeUse[answer.Endpoint.Id] = _lastQuestionNumber;
      await _endpoints.ConnectAsync(answer, cancellationToken).caf();
      RecordSuccess(question.Address);
   }

   void RecordFailure(EndpointAddress address, PeerExchangeFailedException failure)
   {
      _untriedAddresses.Remove(address);
      _failureReporter.Report(address, failure);
      UpdateFailures(failures => failures[address] = failure);
   }

   void RecordSuccess(EndpointAddress address)
   {
      _untriedAddresses.Remove(address);
      _failureReporter.ReportSuccess(address);
      if(_failures.ContainsKey(address)) UpdateFailures(failures => failures.Remove(address));
   }

   void ForgetFailuresOfUnregistered(IReadOnlySet<EndpointAddress> registeredAddresses)
   {
      foreach(var address in _failures.Keys.Where(it => !registeredAddresses.Contains(it)).ToList())
      {
         _failureReporter.Reset(address);
         UpdateFailures(failures => failures.Remove(address));
      }
   }

   void UpdateFailures(Action<Dictionary<EndpointAddress, PeerExchangeFailedException>> update)
   {
      var updated = new Dictionary<EndpointAddress, PeerExchangeFailedException>(_failures);
      update(updated);
      Volatile.Write(ref _failures, updated);
   }
}
