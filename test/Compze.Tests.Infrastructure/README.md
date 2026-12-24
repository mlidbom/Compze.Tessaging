# Compze.Tests.Infrastructure

The neutral part of the test infrastructure: the `[PCT]` matrix of sql layers, containers and transports, its database pool, clocks,
test processes, diagnostics. It uses no part of Compze, only the packages of the fprojs beneath it. What uses Tessaging is in
`Compze.Tessaging.Tests.Infrastructure`. Not published to NuGet.
