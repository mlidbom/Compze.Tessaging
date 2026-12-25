using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

abstract partial class TeventObserverRegistration
{
   sealed class PerUnitOfWork : TeventObserverRegistration
   {
      readonly Func<IReadOnlyList<IPublisherTevent<ITevent>>, IScopeResolver, Task> _observeAsync;

      internal PerUnitOfWork(Type subscribedTeventType, IReadOnlyList<Type> dependencies, Func<IReadOnlyList<IPublisherTevent<ITevent>>, IScopeResolver, Task> observeAsync) : base(subscribedTeventType, dependencies) =>
         _observeAsync = observeAsync;

      internal override IEnumerable<IReadOnlyList<IPublisherTevent<ITevent>>> GetObservations(IReadOnlyList<IPublisherTevent<ITevent>> committedTevents)
      {
         IReadOnlyList<IPublisherTevent<ITevent>> observed = [..GetMatchingTevents(committedTevents)];
         return observed.Count > 0 ? [observed] : [];
      }

      internal override Task ObserveAsync(IReadOnlyList<IPublisherTevent<ITevent>> observation, IScopeResolver scope) => _observeAsync(observation, scope);
   }
}
