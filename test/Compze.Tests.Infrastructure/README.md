# Compze.Tests.Infrastructure

The part of the test infrastructure that doesn't use Tessaging: the `[PCT]` matrix of sql layers, containers and transports, its
database pool, clocks, test processes and diagnostics. It uses nothing from this repository, only packages from other repositories.
The part that uses Tessaging is `Compze.Tessaging.Tests.Infrastructure`. Not published to NuGet.
