using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.TessageBus;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;

namespace Compze.Tessaging.Specifications.HandlerRegistration;

public class When_handlers_declare_their_dependencies : UniversalTestBase
{
   readonly ConcurrentQueue<(Type Tessage, bool Asynchronous, Type[] Dependencies)> _invocations = new();

   [PCT] public Task handlers_that_take_only_the_tessage_are_invoked()
   {
      return VerifyHandlersAsync(0, new HandlerEndpoint
      {
         RegisterOnBuilder = endpoint =>
         {
            endpoint.RegisterTypermediaHandlers(handle =>
            {
               handle.Tueries.ForTuery(HandleWithResult<NumberTuery>());
               handle.Tommands.ForTommand(HandleWithResult<RecordNumberTommand>())
                  .ForTommand(Handle<RecordNumberVoidTommand>());
            });
            endpoint.RegisterTessageBusHandlers(handle =>
            {
               handle.BestEffortTevents.ForTevent(Handle<ICancellationTevent.WithCancellationWaitingHandler>());
               handle.ExactlyOnceTevents.ForTevent(HandleAsync<IHandlingOrderTevent.Unordered>());
               handle.ExactlyOnceTommands.ForTommand(HandleAsync<UnorderedTommand>());
            });
            endpoint.RegisterDeferredTessageBusHandlers(handle => handle.ForTommand(HandleAsync<DeferredStep>()));
         },
         Tueries = handle => handle.ForTuery(HandleWithResultAsync<AddTuery>()),
         TypermediaTommands = handle => handle
            .ForTommand(HandleWithResultAsync<LoopbackTommand>())
            .ForTommand(HandleAsync<ThrowingLoopbackTommand>()),
         BestEffortTevents = handle => handle.ForTevent(HandleAsync<ICancellationTevent.WithCancellationWaitingHandler>()),
         ExactlyOnceTevents = handle => handle.ForTevent(HandleAsync<IHandlingOrderTevent.WithOrderedHandler>()),
         ExactlyOnceTommands = handle => handle.ForTommand(HandleAsync<UnhandledTommand>()),
         DeferredTommands = handle => handle.ForTommand(HandleAsync<OrderedStep>())
      });

      Action<TTessage> Handle<TTessage>() where TTessage : ITessage
         => tessage => Record(tessage);
      Func<TTessage, NumberResource> HandleWithResult<TTessage>() where TTessage : ITessage
         => tessage => Record(tessage);
      Func<TTessage, Task> HandleAsync<TTessage>() where TTessage : ITessage
         => tessage => RecordAsync(tessage);
      Func<TTessage, Task<NumberResource>> HandleWithResultAsync<TTessage>() where TTessage : ITessage
         => tessage => RecordAsync(tessage);
   }

   [PCT] public Task handlers_that_take_one_dependency_receive_it()
   {
      return VerifyHandlersAsync(1, new HandlerEndpoint
      {
         RegisterOnBuilder = endpoint =>
         {
            endpoint.RegisterTypermediaHandlers(handle =>
            {
               handle.Tueries.ForTuery(HandleWithResultAsync<AddTuery>());
               handle.Tommands.ForTommand(HandleWithResultAsync<LoopbackTommand>())
                  .ForTommand(HandleAsync<ThrowingLoopbackTommand>());
            });
            endpoint.RegisterTessageBusHandlers(handle =>
            {
               handle.BestEffortTevents.ForTevent(HandleAsync<ICancellationTevent.WithCancellationWaitingHandler>());
               handle.ExactlyOnceTevents.ForTevent(HandleAsync<IHandlingOrderTevent.Unordered>());
               handle.ExactlyOnceTommands.ForTommand(HandleAsync<UnorderedTommand>());
            });
            endpoint.RegisterDeferredTessageBusHandlers(handle => handle.ForTommand(HandleAsync<DeferredStep>()));
         },
         Tueries = handle => handle.ForTuery(HandleWithResult<NumberTuery>()),
         TypermediaTommands = handle => handle
            .ForTommand(HandleWithResult<RecordNumberTommand>())
            .ForTommand(Handle<RecordNumberVoidTommand>()),
         BestEffortTevents = handle => handle.ForTevent(Handle<ICancellationTevent.WithCancellationWaitingHandler>()),
         ExactlyOnceTevents = handle => handle.ForTevent(HandleAsync<IHandlingOrderTevent.WithOrderedHandler>()),
         ExactlyOnceTommands = handle => handle.ForTommand(HandleAsync<UnhandledTommand>()),
         DeferredTommands = handle => handle.ForTommand(HandleAsync<OrderedStep>())
      });

      Action<TTessage, Dependency1> Handle<TTessage>() where TTessage : ITessage
         => (tessage, first) => Record(tessage, first);
      Func<TTessage, Dependency1, NumberResource> HandleWithResult<TTessage>() where TTessage : ITessage
         => (tessage, first) => Record(tessage, first);
      Func<TTessage, Dependency1, Task> HandleAsync<TTessage>() where TTessage : ITessage
         => (tessage, first) => RecordAsync(tessage, first);
      Func<TTessage, Dependency1, Task<NumberResource>> HandleWithResultAsync<TTessage>() where TTessage : ITessage
         => (tessage, first) => RecordAsync(tessage, first);
   }

   [PCT] public Task fourteen_dependencies_are_resolved_in_parameter_order()
   {
      return VerifyHandlersAsync(14, new HandlerEndpoint
      {
         RegisterOnBuilder = endpoint =>
         {
            endpoint.RegisterTypermediaHandlers(handle =>
            {
               handle.Tueries.ForTuery(HandleWithResult<NumberTuery>());
               handle.Tommands.ForTommand(HandleWithResult<RecordNumberTommand>())
                  .ForTommand(Handle<RecordNumberVoidTommand>());
            });
            endpoint.RegisterTessageBusHandlers(handle =>
            {
               handle.BestEffortTevents.ForTevent(Handle<ICancellationTevent.WithCancellationWaitingHandler>());
               handle.ExactlyOnceTevents.ForTevent(HandleAsync<IHandlingOrderTevent.Unordered>());
               handle.ExactlyOnceTommands.ForTommand(HandleAsync<UnorderedTommand>());
            });
            endpoint.RegisterDeferredTessageBusHandlers(handle => handle.ForTommand(HandleAsync<DeferredStep>()));
         },
         Tueries = handle => handle.ForTuery(HandleWithResultAsync<AddTuery>()),
         TypermediaTommands = handle => handle
            .ForTommand(HandleWithResultAsync<LoopbackTommand>())
            .ForTommand(HandleAsync<ThrowingLoopbackTommand>()),
         BestEffortTevents = handle => handle.ForTevent(HandleAsync<ICancellationTevent.WithCancellationWaitingHandler>()),
         ExactlyOnceTevents = handle => handle.ForTevent(HandleAsync<IHandlingOrderTevent.WithOrderedHandler>()),
         ExactlyOnceTommands = handle => handle.ForTommand(HandleAsync<UnhandledTommand>()),
         DeferredTommands = handle => handle.ForTommand(HandleAsync<OrderedStep>())
      });

      Action<TTessage, Dependency1, Dependency2, Dependency3, Dependency4, Dependency5, Dependency6, Dependency7, Dependency8, Dependency9, Dependency10, Dependency11, Dependency12, Dependency13, Dependency14> Handle<TTessage>() where TTessage : ITessage
         => (tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth) => Record(tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth);
      Func<TTessage, Dependency1, Dependency2, Dependency3, Dependency4, Dependency5, Dependency6, Dependency7, Dependency8, Dependency9, Dependency10, Dependency11, Dependency12, Dependency13, Dependency14, NumberResource> HandleWithResult<TTessage>() where TTessage : ITessage
         => (tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth) => Record(tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth);
      Func<TTessage, Dependency1, Dependency2, Dependency3, Dependency4, Dependency5, Dependency6, Dependency7, Dependency8, Dependency9, Dependency10, Dependency11, Dependency12, Dependency13, Dependency14, Task> HandleAsync<TTessage>() where TTessage : ITessage
         => (tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth) => RecordAsync(tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth);
      Func<TTessage, Dependency1, Dependency2, Dependency3, Dependency4, Dependency5, Dependency6, Dependency7, Dependency8, Dependency9, Dependency10, Dependency11, Dependency12, Dependency13, Dependency14, Task<NumberResource>> HandleWithResultAsync<TTessage>() where TTessage : ITessage
         => (tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth) => RecordAsync(tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth);
   }

   [PCT] public Task fifteen_dependencies_are_resolved_in_parameter_order()
   {
      return VerifyHandlersAsync(15, new HandlerEndpoint
      {
         RegisterOnBuilder = endpoint =>
         {
            endpoint.RegisterTypermediaHandlers(handle =>
            {
               handle.Tueries.ForTuery(HandleWithResultAsync<AddTuery>());
               handle.Tommands.ForTommand(HandleWithResultAsync<LoopbackTommand>())
                  .ForTommand(HandleAsync<ThrowingLoopbackTommand>());
            });
            endpoint.RegisterTessageBusHandlers(handle =>
            {
               handle.BestEffortTevents.ForTevent(HandleAsync<ICancellationTevent.WithCancellationWaitingHandler>());
               handle.ExactlyOnceTevents.ForTevent(HandleAsync<IHandlingOrderTevent.Unordered>());
               handle.ExactlyOnceTommands.ForTommand(HandleAsync<UnorderedTommand>());
            });
            endpoint.RegisterDeferredTessageBusHandlers(handle => handle.ForTommand(HandleAsync<DeferredStep>()));
         },
         Tueries = handle => handle.ForTuery(HandleWithResult<NumberTuery>()),
         TypermediaTommands = handle => handle
            .ForTommand(HandleWithResult<RecordNumberTommand>())
            .ForTommand(Handle<RecordNumberVoidTommand>()),
         BestEffortTevents = handle => handle.ForTevent(Handle<ICancellationTevent.WithCancellationWaitingHandler>()),
         ExactlyOnceTevents = handle => handle.ForTevent(HandleAsync<IHandlingOrderTevent.WithOrderedHandler>()),
         ExactlyOnceTommands = handle => handle.ForTommand(HandleAsync<UnhandledTommand>()),
         DeferredTommands = handle => handle.ForTommand(HandleAsync<OrderedStep>())
      });

      Action<TTessage, Dependency1, Dependency2, Dependency3, Dependency4, Dependency5, Dependency6, Dependency7, Dependency8, Dependency9, Dependency10, Dependency11, Dependency12, Dependency13, Dependency14, Dependency15> Handle<TTessage>() where TTessage : ITessage
         => (tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth, fifteenth) => Record(tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth, fifteenth);
      Func<TTessage, Dependency1, Dependency2, Dependency3, Dependency4, Dependency5, Dependency6, Dependency7, Dependency8, Dependency9, Dependency10, Dependency11, Dependency12, Dependency13, Dependency14, Dependency15, NumberResource> HandleWithResult<TTessage>() where TTessage : ITessage
         => (tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth, fifteenth) => Record(tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth, fifteenth);
      Func<TTessage, Dependency1, Dependency2, Dependency3, Dependency4, Dependency5, Dependency6, Dependency7, Dependency8, Dependency9, Dependency10, Dependency11, Dependency12, Dependency13, Dependency14, Dependency15, Task> HandleAsync<TTessage>() where TTessage : ITessage
         => (tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth, fifteenth) => RecordAsync(tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth, fifteenth);
      Func<TTessage, Dependency1, Dependency2, Dependency3, Dependency4, Dependency5, Dependency6, Dependency7, Dependency8, Dependency9, Dependency10, Dependency11, Dependency12, Dependency13, Dependency14, Dependency15, Task<NumberResource>> HandleWithResultAsync<TTessage>() where TTessage : ITessage
         => (tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth, fifteenth) => RecordAsync(tessage, first, second, third, fourth, fifth, sixth, seventh, eighth, ninth, tenth, eleventh, twelfth, thirteenth, fourteenth, fifteenth);
   }

   NumberResource Record(ITessage tessage, params object[] dependencies) => Record(tessage, false, dependencies);

   async Task<NumberResource> RecordAsync(ITessage tessage, params object[] dependencies)
   {
      await Task.Yield();
      return Record(tessage, true, dependencies);
   }

   NumberResource Record(ITessage tessage, bool asynchronous, object[] dependencies)
   {
      _invocations.Enqueue((tessage.GetType(), asynchronous, dependencies.Select(it => it.GetType()).ToArray()));
      return new NumberResource { Value = dependencies.Length + 1 };
   }

   async Task VerifyHandlersAsync(int dependencyCount, HandlerEndpoint declaration)
   {
      await using(var host = MatrixEndpointHost.Create())
      {
         var endpoint = host.RegisterEndpoint(declaration);
         await host.StartAsync();

         var navigator = endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>();
         (await navigator.GetAsync(new NumberTuery())).Value.Must().Be(dependencyCount + 1);
         (await navigator.GetAsync(new AddTuery())).Value.Must().Be(dependencyCount + 1);
         (await navigator.PostAsync(RecordNumberTommand.Create(1))).Value.Must().Be(dependencyCount + 1);
         (await navigator.PostAsync(LoopbackTommand.Create(1))).Value.Must().Be(dependencyCount + 1);
         await navigator.PostAsync(RecordNumberVoidTommand.Create(1));
         await navigator.PostAsync(new ThrowingLoopbackTommand());

         var publisher = endpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>();
         await publisher.PublishAsync(new CancellationWaitingTevent());
         await publisher.PublishAsync(new UnorderedTevent());
         await publisher.PublishAsync(new TeventWithOrderedHandler());
         var sender = endpoint.ServiceLocator.Resolve<IIndependentTommandSender>();
         await sender.SendAsync(new UnorderedTommand());
         await sender.SendAsync(new UnhandledTommand());
         await sender.SendAsync(new DeferredStep());
         await sender.SendAsync(new OrderedStep());
      }

      _invocations.Count.Must().Be(14);
      Expect<NumberTuery>(false);
      Expect<AddTuery>(true);
      Expect<RecordNumberTommand>(false);
      Expect<LoopbackTommand>(true);
      Expect<RecordNumberVoidTommand>(false);
      Expect<ThrowingLoopbackTommand>(true);
      Expect<CancellationWaitingTevent>(false);
      Expect<CancellationWaitingTevent>(true);
      Expect<UnorderedTevent>(true);
      Expect<TeventWithOrderedHandler>(true);
      Expect<UnorderedTommand>(true);
      Expect<UnhandledTommand>(true);
      Expect<DeferredStep>(true);
      Expect<OrderedStep>(true);

      void Expect<TTessage>(bool asynchronous) =>
         _invocations.Single(it => it.Tessage == typeof(TTessage) && it.Asynchronous == asynchronous)
                     .Dependencies.Must().SequenceEqual(DependencyTypes.Take(dependencyCount));
   }

   sealed class HandlerEndpoint : ExactlyOnceEndpointDeclaration<HandlerEndpoint>, IEndpointIdentity
   {
      public static string Name => "HandlerDependencies";
      public static EndpointId Id => new(Guid.Parse("adccc7d6-5846-415b-8543-f2b4d993bb2f"));

      public required Action<ExactlyOnceEndpointBuilder> RegisterOnBuilder { get; init; }
      public required Action<ITueryHandlerRegistrar> Tueries { get; init; }
      public required Action<ITypermediaTommandHandlerRegistrar> TypermediaTommands { get; init; }
      public required Action<IBestEffortTeventHandlerRegistrar> BestEffortTevents { get; init; }
      public required Action<IExactlyOnceTeventHandlerRegistrar> ExactlyOnceTevents { get; init; }
      public required Action<IExactlyOnceTommandHandlerRegistrar> ExactlyOnceTommands { get; init; }
      public required Action<IDeferredTommandHandlerRegistrar> DeferredTommands { get; init; }

      protected override void Declare(ExactlyOnceEndpointBuilder endpoint) => RegisterOnBuilder(endpoint);
      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => Tueries(handle);
      protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) => TypermediaTommands(handle);
      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => BestEffortTevents(handle);
      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => ExactlyOnceTevents(handle);
      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => ExactlyOnceTommands(handle);
      protected override void RegisterDeferredTommandHandlers(IDeferredTommandHandlerRegistrar handle) => DeferredTommands(handle);

      protected override void RegisterComponents(IComponentRegistrar registrar)
      {
         registrar.RequireTessagingSpecificationTypeMappings();
         RegisterScoped<Dependency1>();
         RegisterScoped<Dependency2>();
         RegisterScoped<Dependency3>();
         RegisterScoped<Dependency4>();
         RegisterScoped<Dependency5>();
         RegisterScoped<Dependency6>();
         RegisterScoped<Dependency7>();
         RegisterScoped<Dependency8>();
         RegisterScoped<Dependency9>();
         RegisterScoped<Dependency10>();
         RegisterScoped<Dependency11>();
         RegisterScoped<Dependency12>();
         RegisterScoped<Dependency13>();
         RegisterScoped<Dependency14>();
         RegisterScoped<Dependency15>();

         void RegisterScoped<TDependency>() where TDependency : class, new() =>
            registrar.Register(Scoped.For<TDependency>().CreatedBy(() => new TDependency()));
      }
   }

   static readonly Type[] DependencyTypes = [typeof(Dependency1), typeof(Dependency2), typeof(Dependency3), typeof(Dependency4), typeof(Dependency5), typeof(Dependency6), typeof(Dependency7), typeof(Dependency8), typeof(Dependency9), typeof(Dependency10), typeof(Dependency11), typeof(Dependency12), typeof(Dependency13), typeof(Dependency14), typeof(Dependency15)];

   sealed class Dependency1;
   sealed class Dependency2;
   sealed class Dependency3;
   sealed class Dependency4;
   sealed class Dependency5;
   sealed class Dependency6;
   sealed class Dependency7;
   sealed class Dependency8;
   sealed class Dependency9;
   sealed class Dependency10;
   sealed class Dependency11;
   sealed class Dependency12;
   sealed class Dependency13;
   sealed class Dependency14;
   sealed class Dependency15;
}
