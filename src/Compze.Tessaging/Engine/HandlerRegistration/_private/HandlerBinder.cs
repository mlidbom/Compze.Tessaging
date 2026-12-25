using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

static partial class HandlerBinder<TContext> where TContext : class, IScopeResolver
{
   static TDependency Get<TDependency>(TContext context) where TDependency : class =>
      typeof(TDependency) == typeof(TContext)
         ? (TDependency)(object)context
         : context.Resolve<TDependency>();

   static IReadOnlyList<Type> GetContainerSuppliedTypes(params ReadOnlySpan<Type> parameterTypes)
   {
      var containerSuppliedTypes = new List<Type>(parameterTypes.Length);
      foreach(var parameterType in parameterTypes)
         if(parameterType != typeof(TContext))
            containerSuppliedTypes.Add(parameterType);
      return containerSuppliedTypes;
   }
}
