using System.Reflection;
using System.Runtime.CompilerServices;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.xUnitMatrix;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>What calls the Server.</summary>
public enum CallerKind
{
   Endpoint,
   TypermediaClient
}

///<summary>Runs a fact as <see cref="PCTAttribute"/> does, for each configured combination of pluggable components, and with each <see cref="CallerKind"/>. So one<br/>
/// specification says how the navigator of an endpoint and that of a <see cref="Compze.Tessaging.Typermedia.Client.TypermediaClient"/> behave, and holds only if both do.</summary>
[AttributeUsage(AttributeTargets.Method)]
sealed class PCTForEachCallerAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
   : MatrixTheoryAttribute<SqlLayer, DIContainer, MatrixTransport, CallerKind>(configurationFileName: null, sourceFilePath: sourceFilePath, sourceLineNumber: sourceLineNumber), IDataAttribute
{
   static readonly IDataAttribute ConfiguredComponents = new PCTAttribute();
   static readonly IDataAttribute EveryCombination = new EveryCombinationAttribute();

   ///<summary>The current fact's caller. A <see cref="PCTAttribute"/> fact's is an endpoint.</summary>
   internal static CallerKind Caller => MatrixCombination.Current.DimensionValues.OfType<CallerKind>().SingleOrDefault(CallerKind.Endpoint);

   ///<summary>The configuration says nothing of callers, so this takes, of every combination there is, those of the components it configures.</summary>
   async ValueTask<IReadOnlyCollection<ITheoryDataRow>> IDataAttribute.GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
   {
      var configured = (await ConfiguredComponents.GetData(testMethod, disposalTracker)).Select(row => $"{row.GetData()[0]}:").ToList();
      return [..(await EveryCombination.GetData(testMethod, disposalTracker)).Where(row => configured.Any($"{row.GetData()[0]}".StartsWith))];
   }

   [AttributeUsage(AttributeTargets.Method)]
   sealed class EveryCombinationAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
      : MatrixTheoryAttribute<SqlLayer, DIContainer, MatrixTransport, CallerKind>(configurationFileName: null, sourceFilePath: sourceFilePath, sourceLineNumber: sourceLineNumber);
}
