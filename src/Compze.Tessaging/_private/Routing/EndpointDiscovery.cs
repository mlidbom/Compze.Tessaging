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

///<summary>Finds the endpoints that an <see cref="IEndpointRegistry"/> lists, and tells <see cref="IDiscoveredEndpoints"/> of each that appears, is replaced or goes.<br/>
/// It asks the process at each registered address which endpoint it is, all addresses at the same time, so that a process that hangs holds up no other.</summary>
///<remarks>One loop reads the registry, and alone calls <see cref="IDiscoveredEndpoints"/>. So connections are dropped and installed one at a time, however<br/>
/// many questions are open. Exactly-once delivery rests on that, and on the order in which answers are used:<br/>
/// see <c>src/Compze.Tessaging/dev_docs/how-endpoints-are-discovered.md</c>.</remarks>
sealed partial class EndpointDiscovery : IAsyncDisposable
{
   ///<summary>How long the loop waits for the registry to signal a change before it reads it anyway. The signal has announced and retracted endpoints<br/>
   /// noticed at once. The interval is for what no signal tells: the addresses of a crashed process disappear without one, and an address that<br/>
   /// couldn't be connected to is tried again.</summary>
   static readonly TimeSpan RegistryReadInterval = TimeSpan.FromSeconds(1);

   ///<summary>How long the process at an address has to answer. Longer than a connection may take to open, so that a connection that can't be opened<br/>
   /// fails with its own, more precise reason.</summary>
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

   ///<summary>The open questions, and those answered whose answer isn't used yet: at most one for each address.</summary>
   readonly Dictionary<EndpointAddress, Question> _questions = [];

   ///<summary>The addresses asked since the loop last woke for another reason than an answer. They aren't asked again before it does, or an address whose<br/>
   /// process answers at once, or whose connection fails at once, would be asked without a pause.</summary>
   readonly HashSet<EndpointAddress> _recentlyAsked = [];

   ///<summary>For each endpoint, the number of the last question that had been asked, of any address, when an answer of the endpoint was last used. Kept for as<br/>
   /// long as discovery runs, also once the connection that the answer led to is gone, so that an earlier process's answer is never used after a later one's.</summary>
   readonly Dictionary<EndpointId, long> _lastQuestionsBeforeUse = [];
   long _lastQuestionNumber;

   ///<summary>The addresses that were registered as discovery began, and still are, whose process hasn't been connected to yet, and hasn't failed to be.</summary>
   readonly HashSet<EndpointAddress> _untriedAddresses = [];

   IReadOnlyDictionary<EndpointAddress, PeerExchangeFailedException> _failures = new Dictionary<EndpointAddress, PeerExchangeFailedException>();
   ///<summary>Reports the addresses that can't be connected to, once for each run of failures rather than each time one is tried.</summary>
   readonly IDeduplicatingFailureReporter<EndpointAddress> _failureReporter;

   ///<param name="registry">The registry to read.</param>
   ///<param name="ignoredAddresses">Registered addresses that discovery leaves out: an endpoint's own.</param>
   ///<param name="transport">Asks the process at an address which endpoint it is.</param>
   ///<param name="typeMap">Resolves the types that an endpoint advertises.</param>
   ///<param name="endpoints">What discovery tells of the endpoints that it finds.</param>
   ///<param name="clock">Measures how long a process takes to answer.</param>
   ///<param name="log">Logs the addresses that can't be connected to.</param>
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

   ///<summary>The number of the last question asked. A question asked later has a higher one.</summary>
   internal long LastQuestionNumber => Volatile.Read(ref _lastQuestionNumber);

   ///<summary>The registered addresses that couldn't be connected to when they were last tried, each with the reason.</summary>
   internal IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections =>
      Volatile.Read(ref _failures).ToDictionary(it => it.Key, it => it.Value.Cause);

   ///<summary>Reads the registry, and completes once the process at every address it lists has answered and been connected to, or has failed to answer in<br/>
   /// time, or the address has left the registry. A failure to read the registry, or to connect to an endpoint that answered, is thrown.</summary>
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

   ///<summary>Starts to keep the connections up to date with the registry, until <see cref="DisposeAsync"/>.</summary>
   ///<param name="onFailed">Called with what ends that before <see cref="DisposeAsync"/> does, if anything.</param>
   internal void StartLoop(Action<Exception> onFailed) => _loop = SurfaceFailureAsync(RunLoopAsync, onFailed);

   ///<summary>Starts as <see cref="StartLoop"/> does, first connecting to the registered endpoints, as <see cref="ConnectToRegisteredEndpointsAsync"/> does,<br/>
   /// all of it without a wait on the calling thread.</summary>
   ///<param name="onConnectedToRegisteredEndpoints">Called once <see cref="ConnectToRegisteredEndpointsAsync"/> has completed.</param>
   ///<param name="onFailed">As for <see cref="StartLoop"/>.</param>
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

   ///<summary>Ends the loop, and waits for it, and so for any connection that it is installing or dropping, then for the open questions, which it cancels.<br/>
   /// Every call waits for the same end.</summary>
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

   ///<summary>Blocks the calling thread, which is to be <see cref="_loopThread"/>, until the registry's membership may have changed, a question has been<br/>
   /// answered, <see cref="RegistryReadInterval"/> has passed or <paramref name="stopping"/> is cancelled.</summary>
   ///<remarks>The loop blocks here almost all the time, for as long as discovery runs. On a thread-pool thread that would hold one of the pool's few threads<br/>
   /// per endpoint: a few endpoints in one process on a small machine then left none free, and every async continuation in the process waited seconds<br/>
   /// for one (found 2026-11-12 as a peer advertisement recording that timed out on a 4-processor CI runner).</remarks>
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

   ///<summary>One pass: drops the connections to addresses that are no longer registered, uses the answers that have arrived since the last pass, and asks who<br/>
   /// listens at each registered address that needs it.</summary>
   ///<remarks>The loop awaits this, and never blocks a thread on it: recording what an endpoint advertises runs in a transaction, and blocking a thread on it<br/>
   /// once stranded the ambient transaction, whose connection then held its locks until the transaction timed out.</remarks>
   ///<remarks>The registry is read first, so whether an address is still registered is judged by what the registry says when an answer is used, not when the<br/>
   /// question was asked. And connections are dropped before others are installed, as when another endpoint takes over what one that is gone handled.</remarks>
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

   ///<summary>Has <see cref="_endpoints"/> connect to the endpoint that answered <paramref name="question"/>, or records the failure to get an answer.</summary>
   ///<remarks>An answer is used only if its question was asked after the last use of an answer of the same endpoint. The process that answered it was then alive after the<br/>
   /// one that gave the answer used last, so it's the same process or a later one. Otherwise it may be an earlier one, whichever was asked first: a question can wait at<br/>
   /// an address until the endpoint's next process listens there. Were an earlier process's advertisement recorded last, tessages for what only the next one<br/>
   /// handles would be stranded for good. So the address is asked again at once instead.</remarks>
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

   ///<summary>Topology churn, not a bug: a listed process may have just crashed, or not be listening yet, or it fails to respond, which is for that process's<br/>
   /// endpoint to handle. The address is tried again.</summary>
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

   ///<summary>Forgets the failures of addresses that have left the registry: a run of failures at one that comes back begins anew.</summary>
   void ForgetFailuresOfUnregistered(IReadOnlySet<EndpointAddress> registeredAddresses)
   {
      foreach(var address in _failures.Keys.Where(it => !registeredAddresses.Contains(it)).ToList())
      {
         _failureReporter.Reset(address);
         UpdateFailures(failures => failures.Remove(address));
      }
   }

   ///<summary>Only the loop changes the failures. Any thread reads them, so the loop replaces the dictionary whole.</summary>
   void UpdateFailures(Action<Dictionary<EndpointAddress, PeerExchangeFailedException>> update)
   {
      var updated = new Dictionary<EndpointAddress, PeerExchangeFailedException>(_failures);
      update(updated);
      Volatile.Write(ref _failures, updated);
   }
}
