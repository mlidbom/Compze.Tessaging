using Xunit;

namespace Compze.Tessaging.IntegrationSpecifications;

[CollectionDefinition(nameof(SpecificationsHoldingEveryThreadPoolThread), DisableParallelization = true)]
#pragma warning disable CA1711 // Identifiers should not have incorrect suffix
public class SpecificationsHoldingEveryThreadPoolThread;
#pragma warning restore CA1711 // Identifiers should not have incorrect suffix
