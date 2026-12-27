using System.Diagnostics;
using System.Globalization;

namespace Compze.Tessaging._private.TessagesInFlight;

sealed class TessageHolderStep
{
   string _step;
   TessageId? _tessageId;
   long _startedAt = Stopwatch.GetTimestamp();

   internal TessageHolderStep(string firstStep) => _step = firstStep;

   internal void StartStep(string step, TessageId? tessageId = null)
   {
      _step = step;
      _tessageId = tessageId;
      _startedAt = Stopwatch.GetTimestamp();
   }

   internal string Describe(TessageId tessageId)
   {
      var step = _step;
      var currentTessageId = _tessageId;
      var duration = $"for {Stopwatch.GetElapsedTime(_startedAt).TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)} s";
      return currentTessageId == null || currentTessageId == tessageId
                ? $"{step}, {duration}"
                : $"waiting behind tessage {currentTessageId}: {step}, {duration}";
   }
}
