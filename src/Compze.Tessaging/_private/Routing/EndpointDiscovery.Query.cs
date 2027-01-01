using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using Compze.Internals.Contracts;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Routing;

sealed partial class EndpointDiscovery
{
   internal sealed class QueryResult
   {
      internal EndpointAddress Address { get; }
      internal EndpointInformation Endpoint { get; }

      internal long QueryNumber { get; }

      internal QueryResult(EndpointAddress address, EndpointInformation endpoint, long queryNumber)
      {
         Address = address;
         Endpoint = endpoint;
         QueryNumber = queryNumber;
      }
   }

   sealed class Query
   {
      readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
      EndpointInformation? _endpoint;
      ExceptionDispatchInfo? _failure;

      internal EndpointAddress Address { get; }

      internal long Number { get; }

      internal CancellationToken OutcomeAvailable { get; }
      internal bool IsOutcomeAvailable => OutcomeAvailable.IsCancellationRequested;

      internal Task Ended => _ended.Task;

      Query(EndpointAddress address, long number, CancellationToken outcomeAvailable)
      {
         Address = address;
         Number = number;
         OutcomeAvailable = outcomeAvailable;
      }

      internal static Query Start(EndpointAddress address, long number, IEndpointInformationQueryTransport transport, ITypeMap typeMap, RemoteCallBudget budget, CancellationToken stopping)
      {
#pragma warning disable CA2000 // The query's thread disposes it.
         var outcomeAvailable = new CancellationTokenSource();
#pragma warning restore CA2000
         var query = new Query(address, number, outcomeAvailable.Token);
         new Thread(() =>
         {
            using(outcomeAvailable)
            {
               query.Execute(transport, typeMap, budget, stopping);
               outcomeAvailable.Cancel();
            }
            query._ended.SetResult();
         }) { IsBackground = true, Name = $"Compze.Tessaging endpoint discovery query to {address}" }.UnsafeStart(); //UnsafeStart, so that no transaction of the starting thread flows into the new thread.
         return query;
      }

      void Execute(IEndpointInformationQueryTransport transport, ITypeMap typeMap, RemoteCallBudget budget, CancellationToken stopping)
      {
         using var call = RemoteCallLifetime.CreateForCaller(budget, stopping);
         try
         {
            var information = transport.Get(new EndpointInformationQuery(), RequestDestination.ForAnyInstanceAt(Address), call.Token);
            AssertRoutable(information, typeMap);
            _endpoint = information;
         }
         catch(OperationCanceledException) when(call.DeadlineExpired)
         {
            _failure = ExceptionDispatchInfo.Capture(PeerExchangeFailedException.FromUnreachablePeer(
               $"The process at {Address.Uri} did not respond in time to the request to identify its endpoint.",
               new TimeoutException($"The process at {Address.Uri} did not identify its endpoint within {QueryTimeout.TotalSeconds:0.#} s.")));
         }
#pragma warning disable CA1031 //The discovery loop reads the outcome. It rethrows the failure unless it is a PeerExchangeFailedException.
         catch(Exception failure) { _failure = ExceptionDispatchInfo.Capture(failure); }
#pragma warning restore CA1031
      }

      void AssertRoutable(EndpointInformation information, ITypeMap typeMap)
      {
         try { _ = new ResolvedAdvertisement(information, typeMap); }
#pragma warning disable CA1031 //Whether this throws depends only on the information that the peer sent.
         catch(Exception invalid) { throw PeerExchangeFailedException.FromInvalidReply(Address, invalid); }
#pragma warning restore CA1031
      }

      internal bool TryGetResult([NotNullWhen(true)] out QueryResult? result, [NotNullWhen(false)] out PeerExchangeFailedException? failure)
      {
         result = null;
         failure = _failure?.SourceException as PeerExchangeFailedException;
         if(failure != null) return false;
         _failure?.Throw();
         result = new QueryResult(Address, _endpoint._assert().NotNull(), Number);
         return true;
      }
   }
}
