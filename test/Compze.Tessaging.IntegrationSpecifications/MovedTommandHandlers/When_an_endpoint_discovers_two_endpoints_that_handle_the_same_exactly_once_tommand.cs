using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.XUnit;

namespace Compze.Tessaging.IntegrationSpecifications.MovedTommandHandlers;

public abstract class When_an_endpoint_discovers_two_endpoints_that_handle_the_same_exactly_once_tommand : MovedTommandHandlerSpecification
{
   readonly List<string> _answers = [];
   IReadOnlyList<string> _handledByOriginal = [];
   IReadOnlyList<string> _handledBySuccessor = [];

   async Task ExchangeTessagesAsync()
   {
      await AwaitSenderIsConnectedToAsync(Original, Successor);

      var navigator = Sender.ServiceLocator.Resolve<IRemotableTypermediaNavigator>();
      _answers.Add((await navigator.GetAsync(new OriginalHandlerTuery())).EndpointName);
      _answers.Add((await navigator.GetAsync(new SuccessorTuery())).EndpointName);

      await Sender.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new SenderTevent(1));
      _handledByOriginal = await Original.AwaitNextHandledAsync(1);
      _handledBySuccessor = await Successor.AwaitNextHandledAsync(1);
   }

   void AssertBothAnswer() => _answers.Must().SequenceEqual(["OriginalHandler", "Successor"]);

   void AssertBothHandleTheTevent()
   {
      _handledByOriginal.Must().SequenceEqual(["tevent 1"]);
      _handledBySuccessor.Must().SequenceEqual(["tevent 1"]);
   }

   public class that_both_run_when_it_starts : When_an_endpoint_discovers_two_endpoints_that_handle_the_same_exactly_once_tommand
   {
      protected override async Task InitializeAsyncInternal()
      {
         await Original.StartAsync();
         await Successor.StartAsync();
         await StartSenderAsync();
         await ExchangeTessagesAsync();
      }

      [PCT] public void each_of_them_answers_its_tuery() => AssertBothAnswer();
      [PCT] public void each_of_them_handles_the_tevent_it_publishes() => AssertBothHandleTheTevent();
   }

   public class the_successor_after_the_original : When_an_endpoint_discovers_two_endpoints_that_handle_the_same_exactly_once_tommand
   {
      protected override async Task InitializeAsyncInternal()
      {
         await StartSenderAsync();
         await Original.StartAsync();
         await AwaitSenderIsConnectedToAsync(Original);
         await Successor.StartAsync();
         await ExchangeTessagesAsync();
      }

      [PCT] public void each_of_them_answers_its_tuery() => AssertBothAnswer();
      [PCT] public void each_of_them_handles_the_tevent_it_publishes() => AssertBothHandleTheTevent();
   }

   public class the_original_after_the_successor : When_an_endpoint_discovers_two_endpoints_that_handle_the_same_exactly_once_tommand
   {
      protected override async Task InitializeAsyncInternal()
      {
         await StartSenderAsync();
         await Successor.StartAsync();
         await AwaitSenderIsConnectedToAsync(Successor);
         await Original.StartAsync();
         await ExchangeTessagesAsync();
      }

      [PCT] public void each_of_them_answers_its_tuery() => AssertBothAnswer();
      [PCT] public void each_of_them_handles_the_tevent_it_publishes() => AssertBothHandleTheTevent();
   }
}
