using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

static partial class HandlerBinder<TContext> where TContext : class, IScopeResolver
{
   static TDependency Get<TDependency>(TContext context) where TDependency : class =>
      typeof(TDependency) == typeof(TContext)
         ? (TDependency)(object)context
         : context.Resolve<TDependency>();

   static IReadOnlyList<Type> SuppliedByContainer(params ReadOnlySpan<Type> parameterTypes)
   {
      var suppliedByContainer = new List<Type>(parameterTypes.Length);
      foreach(var parameterType in parameterTypes)
         if(parameterType != typeof(TContext))
            suppliedByContainer.Add(parameterType);
      return suppliedByContainer;
   }
}
