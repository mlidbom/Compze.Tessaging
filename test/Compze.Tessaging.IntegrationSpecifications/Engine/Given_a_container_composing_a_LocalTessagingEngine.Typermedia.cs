using System.Transactions;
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
   public class with_a_declared_strictly_local_tuery_handler_and_tommand_handler : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<string> _registeredGreeters = [];

      public with_a_declared_strictly_local_tuery_handler_and_tommand_handler() =>
         ComposeContainerWithEngine(engine => engine.RegisterTypermediaHandlers(handle =>
         {
            handle.Tueries.ForTuery((GetGreetingStrictlyLocalTuery tuery) => new Greeting { Message = $"Hello {tuery.Name}!" });
            handle.Tommands.ForTommand((RegisterGreeterStrictlyLocalTommand tommand) => _registeredGreeters.Add(tommand.Name));
         }));

      [PCT] public void executing_the_tuery_through_the_unit_of_work_local_typermedia_navigator_returns_the_handlers_result() =>
         Container.ScopeFactory.ExecuteInIsolatedScope(scope => scope.Resolve<ILocalTypermediaNavigatorSession>().Execute(new GetGreetingStrictlyLocalTuery { Name = "World" }).Message.Must().Be("Hello World!"));

      [PCT] public void executing_the_tommand_through_the_unit_of_work_local_typermedia_navigator_within_a_unit_of_work_invokes_the_handler()
      {
         Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<ILocalTypermediaNavigatorSession>().Execute(new RegisterGreeterStrictlyLocalTommand { Name = "Greta" }));
         _registeredGreeters.Single().Must().Be("Greta");
      }

      [PCT] public void executing_the_tommand_without_a_transaction_fails_stating_the_transaction_policy() =>
         Container.ScopeFactory.ExecuteInIsolatedScope(scope =>
            Invoking(() => scope.Resolve<ILocalTypermediaNavigatorSession>().Execute(new RegisterGreeterStrictlyLocalTommand { Name = "Greta" }))
               .Must().Throw<Exception>().Which.Message.Must().Contain("but there is no ambient transaction"));

      [PCT] public void executing_the_tuery_through_the_independent_local_typermedia_navigator_resolved_from_the_root_returns_the_handlers_result() =>
         Container.RootResolver.Resolve<IIndependentLocalTypermediaNavigator>().Execute(new GetGreetingStrictlyLocalTuery { Name = "World" }).Message.Must().Be("Hello World!");

      [PCT] public void executing_the_tommand_through_the_independent_local_typermedia_navigator_resolved_from_the_root_invokes_the_handler_in_its_own_unit_of_work()
      {
         Container.RootResolver.Resolve<IIndependentLocalTypermediaNavigator>().Execute(new RegisterGreeterStrictlyLocalTommand { Name = "Greta" });
         _registeredGreeters.Single().Must().Be("Greta");
      }

      [PCT] public void executing_through_the_independent_local_typermedia_navigator_from_within_an_ambient_transaction_throws() =>
         Invoking(() =>
                 {
                    using var transactionScope = new TransactionScope();
                    Container.RootResolver.Resolve<IIndependentLocalTypermediaNavigator>().Execute(new GetGreetingStrictlyLocalTuery { Name = "World" });
                 })
                .Must().Throw<Exception>()
                .Which.Message.Must().Contain("ambient transaction");
   }

   public class with_a_declared_result_returning_strictly_local_tommand_handler : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<string> _registeredGreeters = [];

      public with_a_declared_result_returning_strictly_local_tommand_handler() =>
         ComposeContainerWithEngine(engine => engine.RegisterTypermediaHandlers(handle => handle.Tommands
            .ForTommand((RegisterGreeterAndGetTotalCountStrictlyLocalTommand tommand) =>
             {
                _registeredGreeters.Add(tommand.Name);
                return new RegisteredGreeterCount(_registeredGreeters.Count);
             })));

      [PCT] public void executing_the_tommand_through_the_unit_of_work_local_typermedia_navigator_within_a_unit_of_work_invokes_the_handler_and_returns_its_result()
      {
         var totalCount = Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<ILocalTypermediaNavigatorSession>().Execute(new RegisterGreeterAndGetTotalCountStrictlyLocalTommand { Name = "Greta" }));
         totalCount.Value.Must().Be(1);
         _registeredGreeters.Single().Must().Be("Greta");
      }

      [PCT] public void executing_the_tommand_through_the_independent_local_typermedia_navigator_resolved_from_the_root_invokes_the_handler_in_its_own_unit_of_work_and_returns_its_result()
      {
         var totalCount = Container.RootResolver.Resolve<IIndependentLocalTypermediaNavigator>().Execute(new RegisterGreeterAndGetTotalCountStrictlyLocalTommand { Name = "Greta" });
         totalCount.Value.Must().Be(1);
         _registeredGreeters.Single().Must().Be("Greta");
      }
   }
}
