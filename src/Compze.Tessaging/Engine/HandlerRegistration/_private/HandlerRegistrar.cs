using Compze.Internals.Contracts;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

abstract class HandlerRegistrar
{
   volatile bool _isCallbackCompleted;

   internal static void RunCallback<TRegistrar>(TRegistrar registrar, Action<TRegistrar> callback) where TRegistrar : HandlerRegistrar
   {
      try
      {
         callback(registrar);
      }
      finally
      {
         registrar._isCallbackCompleted = true;
      }
   }

   protected void AssertCallbackActive() =>
      State.Assert(!_isCallbackCompleted, () => "The registration callback has ended. The registrar can be used only inside the callback.");
}
