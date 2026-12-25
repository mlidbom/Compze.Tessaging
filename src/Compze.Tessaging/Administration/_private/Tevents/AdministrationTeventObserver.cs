using Compze.DependencyInjection.Abstractions;

namespace Compze.Tessaging.Administration._private.Tevents;

class AdministrationTeventObserver
{
   readonly Func<IAdministrationTevent, bool> _observes;
   readonly Func<IAdministrationTevent, IScopeResolver, Task> _observe;

   AdministrationTeventObserver(Func<IAdministrationTevent, bool> observes, Func<IAdministrationTevent, IScopeResolver, Task> observe)
   {
      _observes = observes;
      _observe = observe;
   }

   internal static AdministrationTeventObserver Create<TAdministrationTevent>(Func<TAdministrationTevent, IScopeResolver, Task> observer) where TAdministrationTevent : IAdministrationTevent =>
      new(tevent => tevent is TAdministrationTevent, (tevent, scope) => observer((TAdministrationTevent)tevent, scope));

   internal bool Observes(IAdministrationTevent tevent) => _observes(tevent);

   internal Task ObserveAsync(IAdministrationTevent tevent, IScopeResolver scope) => _observe(tevent, scope);
}
