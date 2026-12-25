using System.Reflection;
using System.Runtime.CompilerServices;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.xUnitMatrix;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public enum CallerKind
{
   Endpoint,
   TypermediaClient
}

[AttributeUsage(AttributeTargets.Method)]
sealed class PCTForEachCallerAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
   : MatrixTheoryAttribute<SqlLayer, DIContainer, MatrixTransport, CallerKind>(configurationFileName: null, sourceFilePath: sourceFilePath, sourceLineNumber: sourceLineNumber), IDataAttribute
{
   static readonly IDataAttribute ConfiguredComponents = new PCTAttribute();
   static readonly IDataAttribute EveryCombination = new EveryCombinationAttribute();

   internal static CallerKind Caller => MatrixCombination.Current.DimensionValues.OfType<CallerKind>().SingleOrDefault(CallerKind.Endpoint);

   async ValueTask<IReadOnlyCollection<ITheoryDataRow>> IDataAttribute.GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
   {
      var configured = (await ConfiguredComponents.GetData(testMethod, disposalTracker)).Select(row => $"{row.GetData()[0]}:").ToList();
      return [..(await EveryCombination.GetData(testMethod, disposalTracker)).Where(row => configured.Any($"{row.GetData()[0]}".StartsWith))];
   }

   [AttributeUsage(AttributeTargets.Method)]
   sealed class EveryCombinationAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
      : MatrixTheoryAttribute<SqlLayer, DIContainer, MatrixTransport, CallerKind>(configurationFileName: null, sourceFilePath: sourceFilePath, sourceLineNumber: sourceLineNumber);
}
