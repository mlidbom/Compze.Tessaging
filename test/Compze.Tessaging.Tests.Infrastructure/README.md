# Compze.Tessaging.Tests.Infrastructure

The part of the test infrastructure that uses Tessaging: endpoint hosts, typermedia clients, endpoint registries and test doubles
for peers. They use the transport, the container and the sql layer of the current matrix combination. It builds on
`Compze.Tests.Infrastructure`, which uses nothing from this repository. It depends on no store, such as the tevent store, so
Tessaging's specifications don't either. Not published to NuGet.
