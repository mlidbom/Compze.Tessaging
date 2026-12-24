using Compze.Must;
using Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia;

///<summary>The file of the registry of a pure client (<see cref="TypermediaClient"/>) is damaged for a time, so every read of the registry fails. Nobody would be told that<br/>
/// the client had given up, or could start it again, so it goes on, and says why it found no endpoint.</summary>
public class Given_a_pure_client_whose_registry_cannot_be_read : UniversalTestBase
{
   static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(30);

   readonly TemporaryEndpointRegistry _registry = new();
   ServerInstance _server = null!;
   byte[] _undamagedFile = [];
   TypermediaClient? _client;

   protected override async Task InitializeAsyncInternal()
   {
      _server = await ServerInstance.StartAsync();
      _registry.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, _server.Endpoint.Address!);
      _undamagedFile = _registry.ReadBackingFile();
   }

   TypermediaClient BuildClient(TimeSpan? handlerAvailabilityTimeout = null) =>
      _client = MatrixTypermediaClient.Build(_registry.Registry, registrar => registrar.RequireTessagingSpecificationTypeMappings(), handlerAvailabilityTimeout);

   protected override async Task DisposeAsyncInternal()
   {
      if(_client != null) await _client.DisposeAsync();
      await _server.DisposeAsync();
      _registry.Dispose();
   }

   static async Task<NoHandlerForTypermediaTypeException> GetFailureAsync(TypermediaClient client) =>
      (await InvokingAsync(() => client.Navigator.GetAsync(new NumberTuery()).WaitAsync(CallTimeout)).Must().ThrowAsync<NoHandlerForTypermediaTypeException>()).Which;

   [PCT] public async Task a_call_whose_wait_ends_meanwhile_fails_with_the_registrys_failure_as_its_inner_exception()
   {
      _registry.CorruptBackingFile();
      var failure = await GetFailureAsync(BuildClient(handlerAvailabilityTimeout: TimeSpan.Zero));
      failure.InnerException.Must().NotBeNull();
      failure.Message.Must().Contain("The registry of endpoints could not be read").Contain(failure.InnerException!.Message);
      failure.FailedConnections.Count.Must().Be(0);
   }

   [PCT] public async Task a_call_that_waits_goes_to_its_endpoint_once_the_registry_can_be_read()
   {
      _registry.CorruptBackingFile();
      var call = BuildClient().Navigator.GetAsync(new NumberTuery());
      await Task.Delay(TimeSpan.FromMilliseconds(100)); //Usually long enough for the client's first read to fail. The specification holds if it isn't, too.
      call.IsCompleted.Must().BeFalse();
      _registry.RestoreBackingFile(_undamagedFile);
      (await call.WaitAsync(CallTimeout)).Value.Must().Be(1);
   }

   [PCT] public async Task an_endpoint_that_was_found_before_is_still_called()
   {
      var client = BuildClient(handlerAvailabilityTimeout: TimeSpan.Zero);
      await client.Navigator.GetAsync(new NumberTuery()).WaitAsync(CallTimeout);
      _registry.CorruptBackingFile();
      using var timeout = new CancellationTokenSource(CallTimeout);
      while((await GetFailureOfUnhandledCallAsync(client)).InnerException == null) await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);

      (await client.Navigator.GetAsync(new NumberTuery()).WaitAsync(CallTimeout)).Value.Must().Be(1);
   }

   ///<summary>The endpoint has left the registry before, so the client is connected to no process of it, and nothing else than the registry has failed.</summary>
   [PCT] public async Task a_call_to_an_endpoint_that_was_found_before_and_is_gone_fails_with_the_registrys_failure_as_its_inner_exception()
   {
      var client = BuildClient(handlerAvailabilityTimeout: TimeSpan.Zero);
      await client.Navigator.GetAsync(new NumberTuery()).WaitAsync(CallTimeout);
      _registry.Registry.RetractEndpointAddress(ServerDeclaration.Id, _server.Endpoint.Address!);
      using var timeout = new CancellationTokenSource(CallTimeout);
      while(await IsAnsweredAsync()) await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
      _registry.CorruptBackingFile();
      while((await GetFailureOfUnhandledCallAsync(client)).InnerException == null) await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);

      var failure = (await InvokingAsync(() => client.Navigator.GetAsync(new NumberTuery()).WaitAsync(CallTimeout)).Must().ThrowAsync<HandlerUnavailableException>()).Which;
      failure.InnerException.Must().NotBeNull();
      failure.Message.Must().Contain("The registry of endpoints could not be read").Contain(failure.InnerException!.Message);

      async Task<bool> IsAnsweredAsync()
      {
         try
         {
            await client.Navigator.GetAsync(new NumberTuery()).WaitAsync(CallTimeout);
            return true;
         }
         catch(HandlerUnavailableException) { return false; }
      }
   }

   ///<summary>Only the failure of a call shows whether the client has found that it can't read the registry.</summary>
   static async Task<NoHandlerForTypermediaTypeException> GetFailureOfUnhandledCallAsync(TypermediaClient client) =>
      (await InvokingAsync(() => client.Navigator.GetAsync(new UnhandledTuery()).WaitAsync(CallTimeout)).Must().ThrowAsync<NoHandlerForTypermediaTypeException>()).Which;
}
