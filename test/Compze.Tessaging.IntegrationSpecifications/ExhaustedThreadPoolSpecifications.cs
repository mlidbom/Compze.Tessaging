using Xunit;

namespace Compze.Tessaging.IntegrationSpecifications;

[CollectionDefinition(nameof(ExhaustedThreadPoolSpecifications), DisableParallelization = true)]
#pragma warning disable CA1711 // Identifiers should not have incorrect suffix
public class ExhaustedThreadPoolSpecifications;
#pragma warning restore CA1711 // Identifiers should not have incorrect suffix
