using Compze.SystemBX.CollectionsBX.GenericBX;

namespace Compze.Hosting.AcrossMachines._private;

sealed class NamedRegistries
{
   readonly Dictionary<string, NamedRegistry> _registriesByName = new();

   internal NamedRegistry GetOrAdd(string registryName) => _registriesByName.GetOrAdd(registryName, () => new NamedRegistry());
}
