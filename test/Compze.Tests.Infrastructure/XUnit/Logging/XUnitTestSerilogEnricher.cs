using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace Compze.Tests.Infrastructure.XUnit.Logging;

class XUnitTestSerilogEnricher : ILogEventEnricher
{
   public void Enrich(LogEvent logTevent, ILogEventPropertyFactory propertyFactory)
   {
      var testCase = TestContext.Current.TestCase;

      var pluggableComponents = TestCasePluggableComponentsExtractor.TryExtractPluggableComponents();

      logTevent.AddOrUpdateProperty(
         propertyFactory.CreateProperty("XUnit",
                                        new Dictionary<string, object>
                                        {
                                           ["Container"] = pluggableComponents?.DiContainer.ToString() ?? "",
                                           ["SqlLayer"] = pluggableComponents?.SqlLayer.ToString() ?? "",
                                           ["TestClass"] = testCase?.TestClass?.TestClassName ?? "missing",
                                           ["TestName"] = testCase?.TestMethod?.MethodName ?? testCase?.TestCaseDisplayName ?? "missing",
                                        },
                                        destructureObjects: true));
   }
}
