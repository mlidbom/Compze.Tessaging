using Compze.Threading.Tasks;

namespace Compze.Tessaging.Hosting.Testing._private;

sealed class ImmediateDisconnectFailure : ConnectionFailure
{
   internal override async Task FailAsync(Stream connection, CancellationToken endpointStopping) => await connection.DisposeAsync().caf();
}
