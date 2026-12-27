using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._internal;

namespace Compze.Tessaging.Typermedia.Client._private;

sealed class RetryingEndpointRegistry : ICancellableEndpointRegistry
{
   readonly IEndpointRegistry _registry;
   readonly IDeduplicatingFailureReporter _failureReporter;
   IReadOnlyList<EndpointAddress> _lastRead = [];
   Exception? _failure;

   internal RetryingEndpointRegistry(IEndpointRegistry registry)
   {
      _registry = registry;
      _failureReporter = IDeduplicatingFailureReporter.New(failure => this.Log().Error(failure, "Reading the registry through which a typermedia client discovers endpoints failed. The client continues with the endpoints that it knows, and reads the registry again. Consecutive identical failures are logged only once."));
   }

   internal Exception? Failure => Volatile.Read(ref _failure);

   public IEnumerable<EndpointAddress> ServerEndpointAddresses => ReadServerEndpointAddresses(CancellationToken.None);

   static bool IsCancellation(Exception failure, CancellationToken cancellationToken) => failure is OperationCanceledException && cancellationToken.IsCancellationRequested;

#pragma warning disable CA1031 //The registry can be any implementation of the interface, so it can throw anything. The failure isn't hidden. It is logged, but only once while it repeats. A call that finds no handler while the registry can't be read throws an exception that contains it.
   public IEnumerable<EndpointAddress> ReadServerEndpointAddresses(CancellationToken cancellationToken)
   {
      try
      {
         _lastRead = [.._registry is ICancellableEndpointRegistry registry ? registry.ReadServerEndpointAddresses(cancellationToken) : _registry.ServerEndpointAddresses];
         _failureReporter.ReportSuccess();
         Volatile.Write(ref _failure, null);
      }
      catch(Exception failure) when(!IsCancellation(failure, cancellationToken)) { OnFailed(failure); }
      return _lastRead;
   }

   public void AwaitPossibleMembershipChange(TimeSpan timeout, CancellationToken cancellationToken)
   {
      try { _registry.AwaitPossibleMembershipChange(timeout, cancellationToken); }
      catch(Exception failure) when(!IsCancellation(failure, cancellationToken))
      {
         OnFailed(failure);
         cancellationToken.WaitHandle.WaitOne(timeout); //The registry failed instead of waiting. Without this wait, it would be read again and again without a pause.
      }
   }
#pragma warning restore CA1031

   void OnFailed(Exception failure)
   {
      _failureReporter.Report(failure);
      Volatile.Write(ref _failure, failure);
   }
}
