using Compze.DependencyInjection.Abstractions;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

sealed class HandlerDependencies
{
   readonly string _handlerDescription;
   readonly IReadOnlyList<Type> _serviceTypes;

   internal HandlerDependencies(string handlerDescription, IReadOnlyList<Type> serviceTypes)
   {
      _handlerDescription = handlerDescription;
      _serviceTypes = serviceTypes;
   }

   internal IEnumerable<string> DescribeMissingServices(IDependencyInjectionContainer container) =>
      _serviceTypes.Distinct()
                   .SelectMany(serviceType => serviceType == typeof(IUnitOfWorkResolver)
                                                 ? [$"It takes an {nameof(IUnitOfWorkResolver)}, but runs outside any unit of work. Use an {nameof(IScopeResolver)} instead."]
                                                 : container.FindMissingServices(serviceType).Select(it => it.ToString()))
                   .Select(missingService => $"{_handlerDescription}: {missingService}");
}
