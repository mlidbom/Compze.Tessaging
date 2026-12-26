using System.Diagnostics;
using Compze.Internals.SystemBX.ThreadingBX.TasksBX;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

abstract class TessageHandlerWithResult<TTessage, TContext, TResult>
{
   TessageHandlerWithResult(IReadOnlyList<Type> dependencies) => Dependencies = dependencies;

   internal static TessageHandlerWithResult<TTessage, TContext, TResult> Synchronous(Func<TTessage, TContext, TResult> handler) => new SynchronousHandler(handler, []);

   internal static TessageHandlerWithResult<TTessage, TContext, TResult> Synchronous(BoundHandler<Func<TTessage, TContext, TResult>> handler) => new SynchronousHandler(handler.Handler, handler.Dependencies);

   internal static TessageHandlerWithResult<TTessage, TContext, TResult> Asynchronous(Func<TTessage, TContext, CancellationToken, Task<TResult>> handler) => new AsynchronousHandler(handler, []);

   internal static TessageHandlerWithResult<TTessage, TContext, TResult> Asynchronous(BoundHandler<Func<TTessage, TContext, CancellationToken, Task<TResult>>> handler) => new AsynchronousHandler(handler.Handler, handler.Dependencies);

   internal static TessageHandlerWithResult<TTessage, TContext, TResult> Asynchronous(BoundHandler<Func<TTessage, TContext, Task<TResult>>> handler) =>
      new AsynchronousHandler((tessage, context, _) => handler.Handler(tessage, context), handler.Dependencies);

   internal IReadOnlyList<Type> Dependencies { get; }

   internal abstract bool IsSynchronous { get; }

   internal abstract TResult Run(TTessage tessage, TContext context);

   internal abstract Task<TResult> RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken);

   internal abstract TessageHandlerWithResult<TOther, TContext, TOtherResult> Adapt<TOther, TOtherResult>(Func<TOther, TTessage> convert, Func<TTessage, TResult, TOtherResult> convertResult);

   sealed class SynchronousHandler : TessageHandlerWithResult<TTessage, TContext, TResult>
   {
      readonly Func<TTessage, TContext, TResult> _handler;

      internal SynchronousHandler(Func<TTessage, TContext, TResult> handler, IReadOnlyList<Type> dependencies) : base(dependencies) => _handler = handler;

      internal override bool IsSynchronous => true;

      internal override TResult Run(TTessage tessage, TContext context) => _handler(tessage, context);

      internal override Task<TResult> RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken) => Task.FromResult(_handler(tessage, context));

      internal override TessageHandlerWithResult<TOther, TContext, TOtherResult> Adapt<TOther, TOtherResult>(Func<TOther, TTessage> convert, Func<TTessage, TResult, TOtherResult> convertResult) =>
         new TessageHandlerWithResult<TOther, TContext, TOtherResult>.SynchronousHandler((other, context) =>
         {
            var tessage = convert(other);
            return convertResult(tessage, _handler(tessage, context));
         }, Dependencies);
   }

   sealed class AsynchronousHandler : TessageHandlerWithResult<TTessage, TContext, TResult>
   {
      readonly Func<TTessage, TContext, CancellationToken, Task<TResult>> _handler;

      internal AsynchronousHandler(Func<TTessage, TContext, CancellationToken, Task<TResult>> handler, IReadOnlyList<Type> dependencies) : base(dependencies) => _handler = handler;

      internal override bool IsSynchronous => false;

      internal override TResult Run(TTessage tessage, TContext context) =>
         throw new UnreachableException("A synchronous call ran an asynchronous handler. It should have verified that the handler is synchronous before it ran it.");

      internal override Task<TResult> RunAsync(TTessage tessage, TContext context, CancellationToken cancellationToken) => _handler(tessage, context, cancellationToken);

      internal override TessageHandlerWithResult<TOther, TContext, TOtherResult> Adapt<TOther, TOtherResult>(Func<TOther, TTessage> convert, Func<TTessage, TResult, TOtherResult> convertResult) =>
         new TessageHandlerWithResult<TOther, TContext, TOtherResult>.AsynchronousHandler(async (other, context, cancellationToken) =>
         {
            var tessage = convert(other);
            return convertResult(tessage, await _handler(tessage, context, cancellationToken).caf());
         }, Dependencies);
   }
}
