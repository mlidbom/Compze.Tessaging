using System.Threading.Channels;
using System.Transactions;
using Compze.Abstractions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting.SameMachine;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.SerializedDataMigrations.Specifications.TheStoredTypes;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.UnitOfWork;

namespace Compze.Tessaging.SerializedDataMigrations.Specifications.TestInfrastructure;

sealed class Clerk(TimeProvider clock) : ExactlyOnceEndpointDeclaration<Clerk>, IEndpointIdentity
{
   readonly TimeProvider _clock = clock;

   public static string Name => nameof(Clerk);
   public static EndpointId Id { get; } = new(Guid.Parse("3f0d6c2e-8a14-4b7e-9c51-0e2d7a6b4f13"));

   protected override void Declare(ExactlyOnceEndpointBuilder endpoint) => endpoint.Registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
}

sealed class Archive(int version) : ExactlyOnceEndpointDeclaration<Archive>, IEndpointIdentity
{
   readonly int _version = version;
   readonly Channel<Receipt> _filed = Channel.CreateUnbounded<Receipt>();
   readonly Channel<object> _failedHandlingAttempts = Channel.CreateUnbounded<object>();

   public static string Name => nameof(Archive);
   public static EndpointId Id { get; } = new(Guid.Parse("b7a41e93-2c6d-4f08-a5e7-91d3c0b8f624"));

   protected override RetryPolicy RetryPolicy => RetryPolicy.RetryForever;

   internal Task<Receipt> ReadNextFiledReceiptAsync() => _filed.Reader.ReadAsync().AsTask().WaitAsync(MigrationTestApplication.HandlingTimeout);

   internal async Task AwaitFailedHandlingAttemptsAsync(params Type[] tessageTypes)
   {
      var remainingTessageTypes = tessageTypes.ToHashSet();
      while(remainingTessageTypes.Count > 0) remainingTessageTypes.Remove((await ReadNextFailedTessageAsync()).GetType());
   }

   internal Task<object> ReadNextFailedTessageAsync() => _failedHandlingAttempts.Reader.ReadAsync().AsTask().WaitAsync(MigrationTestApplication.HandlingTimeout);

   protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle)
   {
      if(_version == 0) handle.ForTommand((FileReceiptAsOfVersion0 it, IUnitOfWorkResolver _) => FailHandlingAttempt(it), HandlingOrder.Unordered);
      else handle.ForTommand((FileReceipt it, IUnitOfWorkResolver _) => File(it.Receipt));
   }

   protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle)
   {
      if(_version == 0) handle.ForTevent((IReceiptTevent it, IUnitOfWorkResolver _) => FailHandlingAttempt(it), HandlingOrder.Unordered);
      else handle.ForTevent((IReceiptTevent it, IUnitOfWorkResolver _) => File(((ReceiptFiled)it).Receipt));
   }

   void File(Receipt receipt) => Transaction.Current!.OnCommittedSuccessfully(() => _filed.Writer.TryWrite(receipt));

   void FailHandlingAttempt(object tessage)
   {
      _failedHandlingAttempts.Writer.TryWrite(tessage);
      throw new InvalidOperationException("The archive's build of version 0 fails every handling attempt.");
   }
}

sealed class ApplicationEnvironment(InterprocessEndpointRegistry registry) : IEndpointEnvironment
{
   readonly InterprocessEndpointRegistry _registry = registry;

   public void Configure(EndpointBuilder builder)
   {
      builder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());
      builder.ParticipateIn(_registry);
   }

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder builder) =>
      builder.ConfigurePersistence(registrar => registrar.RegisterMatrixEndpointPersistence(ApplicationDomainDatabase.DatabaseName));
}

static class MigrationTestApplication
{
   internal static readonly TimeSpan HandlingTimeout = TimeSpan.FromSeconds(30);
}
