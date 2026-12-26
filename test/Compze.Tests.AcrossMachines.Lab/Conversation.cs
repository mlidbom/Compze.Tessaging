using System.Collections.Concurrent;
using System.Diagnostics;
using Compze.Tessaging.Typermedia;

namespace Compze.Tests.AcrossMachines.Lab;

sealed class Conversation
{
   readonly IRemotableTypermediaNavigator _navigator;
   readonly ConversationOptions _options;
   readonly ConcurrentDictionary<string, Exception> _firstFailuresByKind = new();

   public Conversation(IRemotableTypermediaNavigator navigator, ConversationOptions options)
   {
      _navigator = navigator;
      _options = options;
   }

   public async Task RunAsync()
   {
      var elapsed = Stopwatch.StartNew();
      for(var round = 1; _options.Duration is not {} duration || elapsed.Elapsed < duration; round++)
      {
         var roundNumber = round;
         await Task.WhenAll(Enumerable.Range(1, _options.TueriesPerRound).Select(numberInRound => SendTueryAndReportAsync($"{roundNumber}.{numberInRound}")));
         await Task.Delay(_options.PauseBetweenRounds);
      }
   }

   async Task SendTueryAndReportAsync(string tueryNumber)
   {
      var tueryTimer = Stopwatch.StartNew();
      try
      {
         var response = await _navigator.GetAsync(new RemoteLabTuery(_options.ResponsePayloadCharacters, _options.ResponseDelay), deadline: _options.NewTueryDeadline);
         LabReport.WriteLine($"tuery {tueryNumber} received a response from {response.RespondingMachine} in {LabReport.FormatElapsedMilliseconds(tueryTimer)} ms, carrying {response.Payload.Length} characters");
      }
#pragma warning disable CA1031 // The purpose of the lab is to observe how a tuery fails, whatever it throws. So the failure is reported, and the conversation continues, to show what happens to the next tuery.
      catch(Exception failure)
#pragma warning restore CA1031
      {
         LabReport.WriteLine($"tuery {tueryNumber} FAILED after {LabReport.FormatElapsedMilliseconds(tueryTimer)} ms: {FormatFailureSummary(failure)}");
         ReportFirstFailureDetails(failure);
      }
   }

   static string FormatFailureSummary(Exception failure)
   {
      var exceptionChain = new List<string>();
      for(var current = failure; current != null; current = current.InnerException)
         exceptionChain.Add($"{current.GetType().Name}: {current.Message.ReplaceLineEndings("\n").Split('\n')[0]}");
      return string.Join(" <- ", exceptionChain);
   }

   void ReportFirstFailureDetails(Exception failure)
   {
      if(_firstFailuresByKind.TryAdd(FormatFailureSummary(failure), failure)) LabReport.WriteLine($"the first failure of that kind, in full:{Environment.NewLine}{failure}");
   }
}
