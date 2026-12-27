using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Administration._private.Tevents;

namespace Compze.Tessaging.Administration._private;

static class TessagingAdministrationRegistrar
{
   public static IComponentRegistrar TessagingAdministration(this IComponentRegistrar registrar, IReadOnlyList<AdministrationTeventObserver> administrationTeventObservers)
   {
      AdministrationTeventDispatcher.RegisterWith(registrar, administrationTeventObservers);
      EndpointUnderAdministration.RegisterWith(registrar);
      LocalAdministrationNavigator.RegisterWith(registrar);
      return registrar.Register(Singleton.For<ITessagingAdministration>()
                                         .CreatedBy((LocalAdministrationNavigator localNavigator) => new TessagingAdministration(localNavigator)));
   }
}

class TessagingAdministration(LocalAdministrationNavigator localNavigator) : ITessagingAdministration
{
   public IAdministrationNavigator Navigator { get; } = localNavigator;
}
