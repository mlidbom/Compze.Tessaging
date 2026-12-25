using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Engine;

public partial class Given_a_container_composing_a_LocalTessagingEngine
{
   public class with_strictly_local_tuery_and_tommand_handlers_registered_in_their_asynchronous_forms : Given_a_container_composing_a_LocalTessagingEngine
   {
      int _handlerRuns;

      public with_strictly_local_tuery_and_tommand_handlers_registered_in_their_asynchronous_forms() =>
         ComposeContainerWithEngine(engine => engine.RegisterTypermediaHandlers(handle =>
         {
            handle.Tueries.ForTuery(async (GetGreetingStrictlyLocalTuery tuery) =>
            {
               _handlerRuns++;
               await Task.Yield();
               return new Greeting { Message = $"Hello {tuery.Name}!" };
            });
            handle.Tommands
                  .ForTommand(async (RegisterGreeterStrictlyLocalTommand _) =>
                   {
                      _handlerRuns++;
                      await Task.Yield();
                   })
                  .ForTommand(async (RegisterGreeterAndGetTotalCountStrictlyLocalTommand _) =>
                   {
                      _handlerRuns++;
                      await Task.Yield();
                      return new RegisteredGreeterCount(1);
                   });
         }));

      void ExecuteScopedTuery() =>
         Container.ScopeFactory.ExecuteInIsolatedScope(scope => scope.Resolve<ILocalTypermediaNavigatorSession>().Execute(new GetGreetingStrictlyLocalTuery { Name = "World" }));

      void ExecuteScopedVoidTommand() =>
         Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<ILocalTypermediaNavigatorSession>().Execute(new RegisterGreeterStrictlyLocalTommand { Name = "Greta" }));

      void ExecuteScopedResultTommand() =>
         Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<ILocalTypermediaNavigatorSession>().Execute(new RegisterGreeterAndGetTotalCountStrictlyLocalTommand { Name = "Greta" }));

      IIndependentLocalTypermediaNavigator IndependentNavigator => Container.RootResolver.Resolve<IIndependentLocalTypermediaNavigator>();

      static string GetRejectionMessage(Action synchronousExecution) => Invoking(synchronousExecution).Must().Throw<InvalidOperationException>().Which.Message;

      static bool IsTessageRejectionWithAsyncGuidance<TTessage>(string rejection) =>
         rejection.Contains(typeof(TTessage).Name, StringComparison.Ordinal) && rejection.Contains(nameof(ILocalTypermediaNavigatorSession.ExecuteAsync), StringComparison.Ordinal);

      [PCT] public void the_navigator_sessions_synchronous_execution_of_the_tuery_fails_saying_to_call_ExecuteAsync() =>
         GetRejectionMessage(ExecuteScopedTuery).Must().Satisfy(IsTessageRejectionWithAsyncGuidance<GetGreetingStrictlyLocalTuery>);

      [PCT] public void the_navigator_sessions_synchronous_execution_of_the_tommand_fails_saying_to_call_ExecuteAsync() =>
         GetRejectionMessage(ExecuteScopedVoidTommand).Must().Satisfy(IsTessageRejectionWithAsyncGuidance<RegisterGreeterStrictlyLocalTommand>);

      [PCT] public void the_navigator_sessions_synchronous_execution_of_the_tommand_with_a_result_fails_saying_to_call_ExecuteAsync() =>
         GetRejectionMessage(ExecuteScopedResultTommand).Must().Satisfy(IsTessageRejectionWithAsyncGuidance<RegisterGreeterAndGetTotalCountStrictlyLocalTommand>);

      [PCT] public void the_independent_navigators_synchronous_execution_of_the_tuery_fails_saying_to_call_ExecuteAsync() =>
         GetRejectionMessage(() => IndependentNavigator.Execute(new GetGreetingStrictlyLocalTuery { Name = "World" })).Must().Satisfy(IsTessageRejectionWithAsyncGuidance<GetGreetingStrictlyLocalTuery>);

      [PCT] public void the_independent_navigators_synchronous_execution_of_the_tommand_fails_saying_to_call_ExecuteAsync() =>
         GetRejectionMessage(() => IndependentNavigator.Execute(new RegisterGreeterStrictlyLocalTommand { Name = "Greta" })).Must().Satisfy(IsTessageRejectionWithAsyncGuidance<RegisterGreeterStrictlyLocalTommand>);

      [PCT] public void the_independent_navigators_synchronous_execution_of_the_tommand_with_a_result_fails_saying_to_call_ExecuteAsync() =>
         GetRejectionMessage(() => IndependentNavigator.Execute(new RegisterGreeterAndGetTotalCountStrictlyLocalTommand { Name = "Greta" })).Must().Satisfy(IsTessageRejectionWithAsyncGuidance<RegisterGreeterAndGetTotalCountStrictlyLocalTommand>);

      public class after_each_synchronous_execution_through_the_navigator_session_is_rejected : with_strictly_local_tuery_and_tommand_handlers_registered_in_their_asynchronous_forms
      {
         public after_each_synchronous_execution_through_the_navigator_session_is_rejected()
         {
            Invoking(ExecuteScopedTuery).Must().Throw<InvalidOperationException>();
            Invoking(ExecuteScopedVoidTommand).Must().Throw<InvalidOperationException>();
            Invoking(ExecuteScopedResultTommand).Must().Throw<InvalidOperationException>();
         }

         [PCT] public void no_handler_has_run() => _handlerRuns.Must().Be(0);
      }
   }
}
