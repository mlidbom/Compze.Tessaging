using System.Globalization;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Transport;

sealed class ExecutingRequest(TransportRequest request, TimeProvider clock)
{
   readonly TimeProvider _clock = clock;
   readonly long _startTimestamp = clock.GetTimestamp();

   internal TransportRequest Request { get; } = request;

   internal TimeSpan ElapsedTime => _clock.GetElapsedTime(_startTimestamp);

   internal string Describe(ITypeMap typeMap) => string.Create(CultureInfo.InvariantCulture, $"{Request.Describe(typeMap)}, for {ElapsedTime.TotalSeconds:0.#} s");
}
