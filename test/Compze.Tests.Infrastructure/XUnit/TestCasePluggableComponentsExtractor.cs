using Compze.Tests.Infrastructure.Matrix;
using Compze.xUnitMatrix;
using Xunit;
using Xunit.v3;

namespace Compze.Tests.Infrastructure.XUnit;

static class TestCasePluggableComponentsExtractor
{
   public static PluggableComponents ToPluggableComponents() =>
      new(PCTAttribute.SqlLayer, PCTAttribute.DIContainer, PCTAttribute.Transport);

   public static PluggableComponents? TryExtractPluggableComponents() => IsCurrentTestMatrixCase() ? ToPluggableComponents() : null;

   static bool IsCurrentTestMatrixCase() =>
      TestContext.Current.TestMethod is IXunitTestMethod { Method: var method } && method.IsDefined(typeof(MatrixTheoryAttribute), inherit: true);
}
