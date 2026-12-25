using Compze.Tessaging.Engine.Exceptions;

namespace Compze.Tessaging.Typermedia._private;

sealed class TypermediaRequestRejectedException(Exception cause) : Exception(cause.Message, cause)
{
   internal static THandler GetHandler<THandler>(Type type, Func<Type, THandler> lookup)
   {
      try { return lookup(type); }
      catch(NoHandlerException missing) { throw new TypermediaRequestRejectedException(missing); }
   }
}
