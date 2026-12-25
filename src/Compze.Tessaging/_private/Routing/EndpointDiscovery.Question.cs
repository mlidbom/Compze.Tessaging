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
   internal sealed class Answer
   {
      internal EndpointAddress Address { get; }
      internal EndpointInformation Endpoint { get; }

      internal long QuestionNumber { get; }

      internal Answer(EndpointAddress address, EndpointInformation endpoint, long questionNumber)
      {
         Address = address;
         Endpoint = endpoint;
         QuestionNumber = questionNumber;
      }
   }

   sealed class Question
   {
      readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
      EndpointInformation? _endpoint;
      ExceptionDispatchInfo? _failure;

      internal EndpointAddress Address { get; }

      internal long Number { get; }

      internal CancellationToken Answered { get; }
      internal bool IsAnswered => Answered.IsCancellationRequested;

      internal Task Ended => _ended.Task;

      Question(EndpointAddress address, long number, CancellationToken answered)
      {
         Address = address;
         Number = number;
         Answered = answered;
      }

      internal static Question Ask(EndpointAddress address, long number, IEndpointInformationQueryTransport transport, ITypeMap typeMap, RemoteCallBudget timeToAnswer, CancellationToken stopping)
      {
#pragma warning disable CA2000 // The question's thread disposes it.
         var answered = new CancellationTokenSource();
#pragma warning restore CA2000
         var question = new Question(address, number, answered.Token);
         new Thread(() =>
         {
            using(answered)
            {
               question.AwaitOutcome(transport, typeMap, timeToAnswer, stopping);
               answered.Cancel();
            }
            question._ended.SetResult();
         }) { IsBackground = true, Name = $"Compze.Tessaging asking who listens at {address}" }.UnsafeStart(); //Unsafe: no transaction of the starting thread flows into it.
         return question;
      }

      void AwaitOutcome(IEndpointInformationQueryTransport transport, ITypeMap typeMap, RemoteCallBudget timeToAnswer, CancellationToken stopping)
      {
         using var asking = RemoteCallLifetime.CreateForCaller(timeToAnswer, stopping);
         try
         {
            var answer = transport.Get(new EndpointInformationQuery(), Address, asking.Token);
            AssertRoutable(answer, typeMap);
            _endpoint = answer;
         }
         catch(OperationCanceledException) when(asking.DeadlineExpired)
         {
            _failure = ExceptionDispatchInfo.Capture(PeerExchangeFailedException.FromUnreachablePeer(
               $"The process at {Address.Uri} did not answer in time which endpoint it is.",
               new TimeoutException($"The process at {Address.Uri} did not answer within {AnswerTimeout.TotalSeconds:0.#} s which endpoint it is.")));
         }
#pragma warning disable CA1031 //The loop, which uses the outcome, throws what isn't the failure of an exchange with the process.
         catch(Exception failure) { _failure = ExceptionDispatchInfo.Capture(failure); }
#pragma warning restore CA1031
      }

      void AssertRoutable(EndpointInformation answer, ITypeMap typeMap)
      {
         try { _ = new ResolvedAdvertisement(answer, typeMap); }
#pragma warning disable CA1031 //Only the answer determines what this throws.
         catch(Exception invalid) { throw PeerExchangeFailedException.FromInvalidReply(Address, invalid); }
#pragma warning restore CA1031
      }

      internal bool TryGetAnswer([NotNullWhen(true)] out Answer? answer, [NotNullWhen(false)] out PeerExchangeFailedException? failure)
      {
         answer = null;
         failure = _failure?.SourceException as PeerExchangeFailedException;
         if(failure != null) return false;
         _failure?.Throw();
         answer = new Answer(Address, _endpoint._assert().NotNull(), Number);
         return true;
      }
   }
}
