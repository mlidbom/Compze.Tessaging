using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_a_restarted_endpoint_calls_a_peer_that_it_knows_only_from_before : RedeployedReceiverSpecification
{
   HandlerUnavailableException _failure = null!;

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      using var discovery = new ControlledEndpointDiscovery();

      await using(var receiverEndpoint = new SubscribedReceiver().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment()))
      {
         await receiverEndpoint.StartAsync();
         await using var firstSenderEndpoint = await StartSenderAsync(clock: null);
         await discovery.DiscoverAsync(firstSenderEndpoint, new ControlledEndpointDiscovery.Peer(receiverEndpoint, typeof(AddTuery)));
         await discovery.DiscoverAsync(firstSenderEndpoint);
      }

      using var clock = new RunningFakeTimeProvider();
      await using var senderEndpoint = await StartSenderAsync(clock);
      var call = senderEndpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new AddTuery());
      await clock.AdvanceUntilCompletedAsync(((Task)call).ContinueWith(_ => {}, TaskScheduler.Default), TimeSpan.FromSeconds(1));
      _failure = (await InvokingAsync(() => call).Must().ThrowAsync<HandlerUnavailableException>()).Which;

      async Task<ExactlyOnceEndpoint> StartSenderAsync(TimeProvider? clock)
      {
         var endpoint = new Sender(clock).Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
         await endpoint.StartAsync();
         return endpoint;
      }
   }

   [PCT] public void the_call_fails_when_the_timeout_ends_saying_that_the_peer_is_unavailable() => _failure.Message.Must().Contain(ReceiverId.ToString()).Contain("known but currently unavailable");
   [PCT] public void it_has_no_inner_exception_since_nothing_has_failed() => _failure.InnerException.Must().BeNull();
}
