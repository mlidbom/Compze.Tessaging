using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles
#pragma warning disable CA1812  // Instantiated by the serializer / never instantiated test message types

namespace Compze.Tessaging.Specifications.Typermedia;

///<summary>A pure client (<see cref="TypermediaClient"/>) whose registry lists no endpoint, and which waits for none: navigating fails loud with the no-handler<br/>
/// failure, never silently.</summary>
public class Given_a_pure_client_whose_registry_lists_no_endpoint : UniversalTestBase
{
   readonly TemporaryEndpointRegistry _registry = new();
   readonly TypermediaClient _client;

   public Given_a_pure_client_whose_registry_lists_no_endpoint() =>
      _client = TypermediaClient.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(),
                                       _registry.Registry,
                                       builder => builder.ConfigureTransport(registrar => registrar.RegisterMatrixClientTransport())
                                                         .SetHandlerAvailabilityTimeout(TimeSpan.Zero));

   protected override async Task DisposeAsyncInternal()
   {
      await _client.DisposeAsync();
      _registry.Dispose();
   }

   [PCT] public void getting_a_tuery_throws_NoHandlerForTypermediaTypeException() =>
      Invoking(() => _client.Navigator.Get(new SomeTuery())).Must().Throw<NoHandlerForTypermediaTypeException>();

   [PCT] public void posting_a_tommand_throws_NoHandlerForTypermediaTypeException() =>
      Invoking(() => _client.Navigator.Post(SomeTommand.Create())).Must().Throw<NoHandlerForTypermediaTypeException>();

   // ReSharper disable once ClassNeverInstantiated.Local
   class SomeTueryResult;
   class SomeTuery : Remotable.NonTransactional.Tueries.Tuery<SomeTueryResult>;

   class SomeTommand : Remotable.AtMostOnce.AtMostOnceTypermediaTommand
   {
      SomeTommand() {}
      public static SomeTommand Create() => new() { Id = TessageId.New() };
   }
}
