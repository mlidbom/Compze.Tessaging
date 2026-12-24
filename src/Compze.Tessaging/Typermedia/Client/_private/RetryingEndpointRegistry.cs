using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._internal;

namespace Compze.Tessaging.Typermedia.Client._private;

///<summary>The registry of a <see cref="TypermediaClient"/>, which goes on when a read of it fails: it lists what it listed last, and is read again. An endpoint stops<br/>
/// when it can't read its registry, and whoever hosts it can start it again. Nobody is told that a client has stopped finding endpoints, or starts it again.</summary>
///<remarks>The failure isn't hidden: it's logged, once for each run of failures, and is part of what a call fails with that finds no handler meanwhile<br/>
/// (<see cref="NoHandlerForTypermediaTypeException"/>, <see cref="HandlerUnavailableException"/>).</remarks>
sealed class RetryingEndpointRegistry : ICancellableEndpointRegistry
{
   readonly IEndpointRegistry _registry;
   readonly IDeduplicatingFailureReporter _failureReporter;
   IReadOnlyList<EndpointAddress> _lastRead = [];
   Exception? _failure;

   internal RetryingEndpointRegistry(IEndpointRegistry registry)
   {
      _registry = registry;
      _failureReporter = IDeduplicatingFailureReporter.New(failure => this.Log().Error(failure, "Reading the registry that a typermedia client finds endpoints through failed. The client goes on with the endpoints it knows, and reads the registry again. The log reports again only a failure that differs."));
   }

   ///<summary>Why the registry couldn't be read the last time. Null when it could.</summary>
   internal Exception? Failure => Volatile.Read(ref _failure);

   public IEnumerable<EndpointAddress> ServerEndpointAddresses => ReadServerEndpointAddresses(CancellationToken.None);

   ///<summary>Whether <paramref name="failure"/> is no failure of the registry, but how it returned as <paramref name="cancellationToken"/> was cancelled.</summary>
   static bool IsCancellation(Exception failure, CancellationToken cancellationToken) => failure is OperationCanceledException && cancellationToken.IsCancellationRequested;

#pragma warning disable CA1031 //The registry can be any implementation of the interface, so its failures can be anything. See the remarks above for where they surface.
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
         cancellationToken.WaitHandle.WaitOne(timeout); //The registry didn't wait, so without this it would be read without a pause.
      }
   }
#pragma warning restore CA1031

   void OnFailed(Exception failure)
   {
      _failureReporter.Report(failure);
      Volatile.Write(ref _failure, failure);
   }
}
