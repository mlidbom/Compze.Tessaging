using System.Diagnostics;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

abstract class TessageHandler<TTessage, TContext>
{
   TessageHandler(IReadOnlyList<Type> dependencies) => Dependencies = dependencies;

   internal static TessageHandler<TTessage, TContext> Synchronous(Action<TTessage, TContext> handler) => new SynchronousHandler(handler, []);

   internal static TessageHandler<TTessage, TContext> Synchronous(BoundHandler<Action<TTessage, TContext>> handler) => new SynchronousHandler(handler.Handler, handler.Dependencies);

   internal static TessageHandler<TTessage, TContext> Asynchronous(Func<TTessage, TContext, CancellationToken, Task> handler) => new AsynchronousHandler(handler, []);

   internal static TessageHandler<TTessage, TContext> Asynchronous(BoundHandler<Func<TTessage, TContext, CancellationToken, Task>> handler) => new AsynchronousHandler(handler.Handler, handler.Dependencies);

   internal static TessageHandler<TTessage, TContext> Asynchronous(BoundHandler<Func<TTessage, TContext, Task>> handler) =>
      new AsynchronousHandler((tessage, context, _) => handler.Handler(tessage, context), handler.Dependencies);

   internal IReadOnlyList<Type> Dependencies { get; }

   internal abstract bool IsSynchronous { get; }

   internal abstract void Run(TTessage tessage, TContext context);

   internal abstract Task RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken);

   internal abstract TessageHandler<TOther, TContext> Adapt<TOther>(Func<TOther, TTessage> convert);

   sealed class SynchronousHandler : TessageHandler<TTessage, TContext>
   {
      readonly Action<TTessage, TContext> _handler;

      internal SynchronousHandler(Action<TTessage, TContext> handler, IReadOnlyList<Type> dependencies) : base(dependencies) => _handler = handler;

      internal override bool IsSynchronous => true;

      internal override void Run(TTessage tessage, TContext context) => _handler(tessage, context);

      internal override Task RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken)
      {
         _handler(tessage, context);
         return Task.CompletedTask;
      }

      internal override TessageHandler<TOther, TContext> Adapt<TOther>(Func<TOther, TTessage> convert) =>
         new TessageHandler<TOther, TContext>.SynchronousHandler((other, context) => _handler(convert(other), context), Dependencies);
   }

   sealed class AsynchronousHandler : TessageHandler<TTessage, TContext>
   {
      readonly Func<TTessage, TContext, CancellationToken, Task> _handler;

      internal AsynchronousHandler(Func<TTessage, TContext, CancellationToken, Task> handler, IReadOnlyList<Type> dependencies) : base(dependencies) => _handler = handler;

      internal override bool IsSynchronous => false;

      internal override void Run(TTessage tessage, TContext context) =>
         throw new UnreachableException("A synchronous call ran an asynchronous handler. It should have verified that the handler is synchronous before it ran it.");

      internal override Task RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken) => _handler(tessage, context, cancellationToken);

      internal override TessageHandler<TOther, TContext> Adapt<TOther>(Func<TOther, TTessage> convert) =>
         new TessageHandler<TOther, TContext>.AsynchronousHandler((other, context, cancellationToken) => _handler(convert(other), context, cancellationToken), Dependencies);
   }
}
