using Compze.DependencyInjection.Abstractions;

namespace Compze.Tessaging.Administration._private.Tevents;

class AdministrationTeventObserver
{
   readonly Func<IAdministrationTevent, bool> _canObserve;
   readonly Func<IAdministrationTevent, IScopeResolver, Task> _observe;

   AdministrationTeventObserver(Func<IAdministrationTevent, bool> canObserve, Func<IAdministrationTevent, IScopeResolver, Task> observe)
   {
      _canObserve = canObserve;
      _observe = observe;
   }

   internal static AdministrationTeventObserver Create<TAdministrationTevent>(Func<TAdministrationTevent, IScopeResolver, Task> observer) where TAdministrationTevent : IAdministrationTevent =>
      new(tevent => tevent is TAdministrationTevent, (tevent, scope) => observer((TAdministrationTevent)tevent, scope));

   internal bool CanObserve(IAdministrationTevent tevent) => _canObserve(tevent);

   internal Task ObserveAsync(IAdministrationTevent tevent, IScopeResolver scope) => _observe(tevent, scope);
}
