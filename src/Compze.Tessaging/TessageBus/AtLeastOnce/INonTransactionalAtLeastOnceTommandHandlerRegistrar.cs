using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>Registers handlers of <see cref="IAtLeastOnceTommand"/>s that run outside any transaction, each with a<br/>
/// <see cref="TommandExecutionPolicy{TTommand}"/>.</summary>
///<remarks>A handler runs again after an attempt that failed or was interrupted, so its work must be safe to<br/>
/// repeat. It can take an <see cref="ITommandHandlingAttempt"/> as a parameter.</remarks>
public interface INonTransactionalAtLeastOnceTommandHandlerRegistrar
{
   internal INonTransactionalAtLeastOnceTommandHandlerRegistrar Register<TTommand>(BoundHandler<Func<TTommand, IScopeResolver, Func<TommandHandlerResult>>> handler, TommandExecutionPolicy<TTommand> policy)
      where TTommand : IAtLeastOnceTommand;

   internal INonTransactionalAtLeastOnceTommandHandlerRegistrar Register<TTommand>(BoundHandler<Func<TTommand, IScopeResolver, Func<Task<TommandHandlerResult>>>> handler, TommandExecutionPolicy<TTommand> policy)
      where TTommand : IAtLeastOnceTommand;
}
