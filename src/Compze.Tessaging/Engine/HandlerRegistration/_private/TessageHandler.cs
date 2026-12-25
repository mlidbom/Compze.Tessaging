using System.Diagnostics;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

abstract class TessageHandler<TTessage, TContext>
{
   TessageHandler(IReadOnlyList<Type> dependencies) => Dependencies = dependencies;

   internal static TessageHandler<TTessage, TContext> Synchronous(Action<TTessage, TContext> handler) => new SynchronousForm(handler, []);

   internal static TessageHandler<TTessage, TContext> Synchronous(BoundHandler<Action<TTessage, TContext>> handler) => new SynchronousForm(handler.Handler, handler.Dependencies);

   internal static TessageHandler<TTessage, TContext> Asynchronous(Func<TTessage, TContext, CancellationToken, Task> handler) => new AsynchronousForm(handler, []);

   internal static TessageHandler<TTessage, TContext> Asynchronous(BoundHandler<Func<TTessage, TContext, CancellationToken, Task>> handler) => new AsynchronousForm(handler.Handler, handler.Dependencies);

   internal static TessageHandler<TTessage, TContext> Asynchronous(BoundHandler<Func<TTessage, TContext, Task>> handler) =>
      new AsynchronousForm((tessage, context, _) => handler.Handler(tessage, context), handler.Dependencies);

   internal IReadOnlyList<Type> Dependencies { get; }

   internal abstract bool IsSynchronous { get; }

   internal abstract void Run(TTessage tessage, TContext context);

   internal abstract Task RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken);

   internal abstract TessageHandler<TOther, TContext> Adapt<TOther>(Func<TOther, TTessage> convert);

   sealed class SynchronousForm : TessageHandler<TTessage, TContext>
   {
      readonly Action<TTessage, TContext> _handler;

      internal SynchronousForm(Action<TTessage, TContext> handler, IReadOnlyList<Type> dependencies) : base(dependencies) => _handler = handler;

      internal override bool IsSynchronous => true;

      internal override void Run(TTessage tessage, TContext context) => _handler(tessage, context);

      internal override Task RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken)
      {
         _handler(tessage, context);
         return Task.CompletedTask;
      }

      internal override TessageHandler<TOther, TContext> Adapt<TOther>(Func<TOther, TTessage> convert) =>
         new TessageHandler<TOther, TContext>.SynchronousForm((other, context) => _handler(convert(other), context), Dependencies);
   }

   sealed class AsynchronousForm : TessageHandler<TTessage, TContext>
   {
      readonly Func<TTessage, TContext, CancellationToken, Task> _handler;

      internal AsynchronousForm(Func<TTessage, TContext, CancellationToken, Task> handler, IReadOnlyList<Type> dependencies) : base(dependencies) => _handler = handler;

      internal override bool IsSynchronous => false;

      internal override void Run(TTessage tessage, TContext context) =>
         throw new UnreachableException("A synchronous call runs a handler only once it has made sure the handler is synchronous.");

      internal override Task RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken) => _handler(tessage, context, cancellationToken);

      internal override TessageHandler<TOther, TContext> Adapt<TOther>(Func<TOther, TTessage> convert) =>
         new TessageHandler<TOther, TContext>.AsynchronousForm((other, context, cancellationToken) => _handler(convert(other), context, cancellationToken), Dependencies);
   }
}
