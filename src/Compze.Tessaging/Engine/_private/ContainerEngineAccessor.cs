namespace Compze.Tessaging.Engine._private;

sealed class ContainerEngineAccessor
{
   LocalTessagingEngine? _created;

   internal LocalTessagingEngine? EngineOrNull => Volatile.Read(ref _created);

   internal void SetEngine(LocalTessagingEngine engine) => Volatile.Write(ref _created, engine);
}
