using Compze.Tessaging.Engine._private;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Validation._internal;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

abstract partial class TeventObserverRegistration
{
   TeventObserverRegistration(Type subscribedTeventType, IReadOnlyList<Type> dependencies)
   {
      SubscribedTeventType = subscribedTeventType;
      Dependencies = dependencies;
      SubscribedWrapperType = PublisherTevent.GetWrapperInterfaceType(subscribedTeventType);
   }

   internal static TeventObserverRegistration ForEachTevent<TTevent>(BoundHandler<Func<TTevent, IScopeResolver, Task>> observer) where TTevent : ITevent
   {
      TessageInspector.AssertValidForSubscription<TTevent>();
      return new PerTevent(typeof(TTevent), observer.Dependencies, (wrappedTevent, scope) => observer.Handler(GetSubscribedTevent<TTevent>(wrappedTevent), scope));
   }

   internal static TeventObserverRegistration ForEachTevent<TTevent>(BoundHandler<Action<TTevent, IScopeResolver>> observer) where TTevent : ITevent =>
      ForEachTevent(ReturningCompletedTask(observer));

   internal static TeventObserverRegistration ForTeventsPerUnitOfWork<TTevent>(BoundHandler<Func<IReadOnlyList<TTevent>, IScopeResolver, Task>> observer) where TTevent : ITevent
   {
      TessageInspector.AssertValidForSubscription<TTevent>();
      return new PerUnitOfWork(typeof(TTevent), observer.Dependencies, (wrappedTevents, scope) => observer.Handler([..wrappedTevents.Select(GetSubscribedTevent<TTevent>)], scope));
   }

   internal static TeventObserverRegistration ForTeventsPerUnitOfWork<TTevent>(BoundHandler<Action<IReadOnlyList<TTevent>, IScopeResolver>> observer) where TTevent : ITevent =>
      ForTeventsPerUnitOfWork(ReturningCompletedTask(observer));

   static BoundHandler<Func<TObserved, IScopeResolver, Task>> ReturningCompletedTask<TObserved>(BoundHandler<Action<TObserved, IScopeResolver>> observer) =>
      new((observed, scope) =>
      {
         observer.Handler(observed, scope);
         return Task.CompletedTask;
      }, observer.Dependencies);

   internal Type SubscribedTeventType { get; }

   internal IReadOnlyList<Type> Dependencies { get; }

   Type SubscribedWrapperType { get; }

   internal bool IsMatchingWrapperType(Type wrapperTeventType) => SubscribedWrapperType.IsAssignableFrom(wrapperTeventType);

   internal bool IsSubscriptionCoveredBy(Type teventType) =>
      PublisherTevent.GetWrapperInterfaceType(teventType).IsAssignableFrom(SubscribedWrapperType);

   internal abstract IEnumerable<IReadOnlyList<IPublisherTevent<ITevent>>> GetObservations(IReadOnlyList<IPublisherTevent<ITevent>> committedTevents);

   internal abstract Task ObserveAsync(IReadOnlyList<IPublisherTevent<ITevent>> observation, IScopeResolver scope);

   IEnumerable<IPublisherTevent<ITevent>> GetMatchingTevents(IReadOnlyList<IPublisherTevent<ITevent>> committedTevents) =>
      committedTevents.Where(it => IsMatchingWrapperType(it.GetType()));

   static TTevent GetSubscribedTevent<TTevent>(IPublisherTevent<ITevent> wrappedTevent) where TTevent : ITevent =>
      typeof(TTevent).Is<IPublisherTevent<ITevent>>() ? (TTevent)wrappedTevent : (TTevent)wrappedTevent.Tevent;
}
