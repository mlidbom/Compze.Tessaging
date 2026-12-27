using System.Threading.Channels;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

using BookArchive = Library.ArchiveTommand<Dictionary<string, Dictionary<string, Dictionary<string, Dictionary<string, Dictionary<string, List<Library.Book>[]>>>>>>;

public abstract class RestartedReceiverSpecification : RestartedHostSpecification
{
   static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

   readonly Channel<ITessageMarkedFailed> _marks = Channel.CreateUnbounded<ITessageMarkedFailed>();
   readonly Channel<TessageId> _handled = Channel.CreateUnbounded<TessageId>();
   readonly Channel<TessageId> _failedHandlingAttempts = Channel.CreateUnbounded<TessageId>();
   IDependencyInjectionContainer? _remappedRootContainer;
   ExactlyOnceEndpoint? _sender;
   ExactlyOnceEndpoint? _receiver;

   protected ExactlyOnceEndpoint Receiver => _receiver._assert().NotNull();
   protected IAdministrationNavigator Administration => Receiver.ServiceLocator.Resolve<ITessagingAdministration>().Navigator;

   protected bool ShouldHandlingSucceed { get; set; }

   protected virtual RetryPolicy ReceiverRetryPolicy => RetryPolicy.GiveUpAfter(TimeSpan.Zero);

   protected async Task StartWithSenderAsync()
   {
      var host = await BuildNextHostAsync();
      _receiver = host.RegisterEndpoint(new ReceiverDeclaration(this, AvailableTypes.All));
      _sender = host.RegisterEndpoint(new SenderDeclaration());
      await host.StartAsync();
      await host.AwaitEndpointsHaveDiscoveredEachOtherAsync();
   }

   protected Task RestartReceiverAsync(AvailableTypes types) => RestartReceiverAsync(types, RootContainer);

   protected async Task RestartReceiverAsync(ITypeMap typeMap)
   {
      var builder = RootContainer.CreateCloneContainerBuilder();
      builder.Registrar.Register(Singleton.For<ITypeMap>().Instance(typeMap));
      _remappedRootContainer = builder.Build();
      await RestartReceiverAsync(AvailableTypes.All, _remappedRootContainer);
   }

   async Task RestartReceiverAsync(AvailableTypes types, IDependencyInjectionContainer rootContainer)
   {
      var host = await BuildNextHostAsync(rootContainer);
      _receiver = host.RegisterEndpoint(new ReceiverDeclaration(this, types));
      await host.StartAsync();
   }

   protected async Task SendAsync(IExactlyOnceTommand tommand) => await _sender!.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(tommand);
   protected async Task PublishAsync(ITevent tevent) => await _sender!.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(tevent);

   protected async Task<ITessageMarkedFailed> AwaitNextNewFailureMarkAsync()
   {
      await Host.AwaitHandlingFailureAsync<ITessage>(Timeout);
      return await AwaitNextFailureMarkAsync();
   }

   protected Task<ITessageMarkedFailed> AwaitNextFailureMarkAsync() => AwaitNextAsync(_marks);

   protected Task<TessageId> AwaitNextHandledAsync() => AwaitNextAsync(_handled);

   protected Task<TessageId> AwaitNextFailedHandlingAttemptAsync() => AwaitNextAsync(_failedHandlingAttempts);

   async Task<T> AwaitNextAsync<T>(Channel<T> channel)
   {
      var next = channel.Reader.ReadAsync().AsTask();
      await await Task.WhenAny(next, Receiver.Stopped).WaitAsync(Timeout);
      return await next;
   }

   protected async Task<IReadOnlyList<FailedTessageResource>> ListFailedTessagesAsync() => (await Administration.GetAsync(EndpointAdministration.FailedTessages)).FailedTessages;

   protected override async Task DisposeAsyncInternal()
   {
      try
      {
         await StopHostAsync();
      }
      finally
      {
         if(_remappedRootContainer != null) await _remappedRootContainer.DisposeAsync();
         await base.DisposeAsyncInternal();
      }
   }

   Task HandleAsync(TessageId tessageId)
   {
      if(!ShouldHandlingSucceed) throw new IntentionalHandlerFailureException(1, 1);
      _handled.Writer.TryWrite(tessageId);
      return Task.CompletedTask;
   }

   sealed class SenderDeclaration : ExactlyOnceEndpointDeclaration<SenderDeclaration>, IEndpointIdentity
   {
      public static string Name => "Sender";
      public static EndpointId Id { get; } = new(Guid.Parse("a35b3c5e-9a05-4cc4-b2f5-2f1d9f0be2a7"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappings(AvailableTypes.All);
   }

   sealed class ReceiverDeclaration : ExactlyOnceEndpointDeclaration<ReceiverDeclaration>, IEndpointIdentity
   {
      public static string Name => "Receiver";
      public static EndpointId Id { get; } = new(Guid.Parse("cf0c1a83-5c0f-4c0e-8a51-6d2f0c5b7e94"));

      readonly RestartedReceiverSpecification _specification;
      readonly AvailableTypes _types;

      internal ReceiverDeclaration(RestartedReceiverSpecification specification, AvailableTypes types)
      {
         _specification = specification;
         _types = types;
      }

      protected override RetryPolicy RetryPolicy => _specification.ReceiverRetryPolicy;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappings(_types);

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle)
      {
         if(!_types.HasFlag(AvailableTypes.Specifications)) return;
         handle.ForTommand((NumberedExactlyOnceTommand it, IUnitOfWorkResolver _) => _specification.HandleAsync(it.Id))
               .ForTommand((BookArchive it, IUnitOfWorkResolver _) => _specification.HandleAsync(it.Id));
      }

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) =>
         handle.ForTevent((IExactlyOnceTevent it, IUnitOfWorkResolver _) => _specification.HandleAsync(it.Id));

      protected override void ObserveAdministrationTevents(IAdministrationTeventObservationRegistrar observe) => observe
         .ForTevent((ITessageMarkedFailed marked, IScopeResolver _) =>
          {
             _specification._marks.Writer.TryWrite(marked);
             return Task.CompletedTask;
          })
         .ForTevent((ITessageHandlingAttemptFailed attempt, IScopeResolver _) =>
          {
             _specification._failedHandlingAttempts.Writer.TryWrite(attempt.TessageId);
             return Task.CompletedTask;
          });
   }
}
