namespace Compze.Tessaging.Engine.HandlerRegistration._private;

sealed class BoundHandler<TDelegate> where TDelegate : Delegate
{
   internal BoundHandler(TDelegate handler, IReadOnlyList<Type> dependencies)
   {
      Handler = handler;
      Dependencies = dependencies;
   }

   internal TDelegate Handler { get; }

   internal IReadOnlyList<Type> Dependencies { get; }
}
