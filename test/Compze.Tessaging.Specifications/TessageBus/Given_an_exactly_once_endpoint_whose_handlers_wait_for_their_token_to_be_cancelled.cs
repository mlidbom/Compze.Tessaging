using Compze.Tests.Infrastructure.Matrix;
using System.Collections.Concurrent;
using System.Diagnostics;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.TessageBus;

public abstract class Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled : UniversalTestBase
{
   static readonly WaitTimeout HandlingTimeout = WaitTimeout.Seconds(30);

   readonly TestingEndpointHost _host;
   readonly ExactlyOnceEndpoint _endpoint;
   readonly IThreadGate _handlersStarted = IThreadGate.NewOpen(HandlingTimeout, nameof(_handlersStarted));
   readonly ConcurrentQueue<string> _cancelledHandlers = new();

   protected Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled()
   {
      _host = MatrixEndpointHost.Create();
      _endpoint = _host.RegisterEndpoint(new TestEndpoint(this));
   }

   protected IReadOnlyList<string> CancelledHandlerTessageTypes => [.. _cancelledHandlers];

   protected IIndependentTommandSender IndependentTommandSender => _endpoint.ServiceLocator.Resolve<IIndependentTommandSender>();
   protected IIndependentTeventPublisher IndependentTeventPublisher => _endpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>();

   protected async Task ExecuteInUnitOfWorkAsync(Func<IUnitOfWorkResolver, Task> work) =>
      await _endpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(work);

   protected async Task<OperationCanceledException?> CaptureExceptionOnHandlerCancellationAsync(Func<CancellationToken, Task> sendOrPublish)
   {
      using var cancellation = new CancellationTokenSource();
      var sendOrPublishTask = sendOrPublish(cancellation.Token);
      await _handlersStarted.AwaitPassedThroughCountEqualToAsync(1, timeout: HandlingTimeout);
      await cancellation.CancelAsync();
      try
      {
         await sendOrPublishTask;
         return null;
      }
      catch(OperationCanceledException exception)
      {
         return exception;
      }
   }

   protected override async Task InitializeAsyncInternal() => await _host.StartAsync();

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   async Task AwaitCancellationAsync(object tessage, CancellationToken cancellationToken)
   {
      await _handlersStarted.AwaitPassThroughAsync(CancellationToken.None);
      try
      {
         await Task.Delay(TimeSpan.FromMinutes(1), cancellationToken);
      }
      catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested)
      {
         _cancelledHandlers.Enqueue(tessage.GetType().Name);
         throw;
      }
      throw new TimeoutException($"The token passed to the handler of {tessage.GetType().Name} was not cancelled within a minute.");
   }

   public class when_an_independent_send_of_a_tommand_it_handles_has_its_token_cancelled_while_the_handler_waits : Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled
   {
      OperationCanceledException? _sendException;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _sendException = await CaptureExceptionOnHandlerCancellationAsync(
                                async token => await IndependentTommandSender.SendAsync(new CancellationWaitingTommand(), token));
      }

      [PCT] public void the_tommands_handler_is_cancelled() =>
         CancelledHandlerTessageTypes.Must().SequenceEqual([nameof(CancellationWaitingTommand)]);

      [PCT] public void the_send_throws_an_OperationCanceledException() => _sendException.Must().NotBeNull();
   }

   public class when_a_send_within_a_unit_of_work_of_a_tommand_it_handles_has_its_token_cancelled_while_the_handler_waits : Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled
   {
      OperationCanceledException? _sendException;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _sendException = await CaptureExceptionOnHandlerCancellationAsync(
                                async token => await ExecuteInUnitOfWorkAsync(async unitOfWork => await unitOfWork.Resolve<IUnitOfWorkTommandSender>().SendAsync(new CancellationWaitingTommand(), token)));
      }

      [PCT] public void the_tommands_handler_is_cancelled() =>
         CancelledHandlerTessageTypes.Must().SequenceEqual([nameof(CancellationWaitingTommand)]);

      [PCT] public void the_send_throws_an_OperationCanceledException() => _sendException.Must().NotBeNull();
   }

   public class when_an_independent_publish_of_a_tevent_it_handles_has_its_token_cancelled_while_the_handler_waits : Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled
   {
      OperationCanceledException? _publicationException;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _publicationException = await CaptureExceptionOnHandlerCancellationAsync(
                                   async token => await IndependentTeventPublisher.PublishAsync(new CancellationWaitingTevent(), token));
      }

      [PCT] public void the_tevents_handler_is_cancelled() =>
         CancelledHandlerTessageTypes.Must().SequenceEqual([nameof(CancellationWaitingTevent)]);

      [PCT] public void the_publish_throws_an_OperationCanceledException() => _publicationException.Must().NotBeNull();
   }

   public class when_a_publish_within_a_unit_of_work_of_a_tevent_it_handles_has_its_token_cancelled_while_the_handler_waits : Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled
   {
      OperationCanceledException? _publicationException;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _publicationException = await CaptureExceptionOnHandlerCancellationAsync(
                                   async token => await ExecuteInUnitOfWorkAsync(async unitOfWork => await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(new CancellationWaitingTevent(), token)));
      }

      [PCT] public void the_tevents_handler_is_cancelled() =>
         CancelledHandlerTessageTypes.Must().SequenceEqual([nameof(CancellationWaitingTevent)]);

      [PCT] public void the_publish_throws_an_OperationCanceledException() => _publicationException.Must().NotBeNull();
   }

   public class when_a_tommand_no_endpoint_handles_is_sent_with_a_cancelled_token : Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled
   {
      TimeSpan _sendDuration;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var sendStartedAt = Stopwatch.GetTimestamp();
         await InvokingAsync(async () => await IndependentTommandSender.SendAsync(new UnhandledTommand(), new CancellationToken(canceled: true)))
              .Must().ThrowAsync<OperationCanceledException>();
         _sendDuration = Stopwatch.GetElapsedTime(sendStartedAt);
      }

      //If the wait didn't get the token, the send would wait until the endpoint's 30-second handler-availability timeout had
      //expired.
      [PCT] public void the_send_gives_up_without_waiting_for_a_receiver_to_bind_the_tommand_to() => _sendDuration.Must().BeLessThan(TimeSpan.FromSeconds(10));
   }

   class TestEndpoint : ExactlyOnceEndpointDeclaration<TestEndpoint>, IEndpointIdentity
   {
      public static string Name => "CancellableHandlers";
      public static EndpointId Id => new(Guid.Parse("C4E7A2B9-5D18-4F63-9A0E-71B3D6C84F25"));

      readonly Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled _specification;
      internal TestEndpoint(Given_an_exactly_once_endpoint_whose_handlers_wait_for_their_token_to_be_cancelled specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((CancellationWaitingTommand tommand, IUnitOfWorkResolver _, CancellationToken cancellationToken) => _specification.AwaitCancellationAsync(tommand, cancellationToken));

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle
         .ForTevent((ICancellationTevent.WithCancellationWaitingHandler tevent, IUnitOfWorkResolver _, CancellationToken cancellationToken) => _specification.AwaitCancellationAsync(tevent, cancellationToken));
   }
}
