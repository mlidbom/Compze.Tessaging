using Compze.DependencyInjection.Abstractions;

namespace Compze.Tessaging.Administration._private.Tevents;

class AdministrationTeventObservationRegistrar(Action<AdministrationTeventObserver> addObserver) : IAdministrationTeventObservationRegistrar
{
   readonly Action<AdministrationTeventObserver> _addObserver = addObserver;

   public IAdministrationTeventObservationRegistrar ForTevent<TAdministrationTevent>(Func<TAdministrationTevent, IScopeResolver, Task> observer)
      where TAdministrationTevent : IAdministrationTevent
   {
      _addObserver(AdministrationTeventObserver.Create(observer));
      return this;
   }
}
