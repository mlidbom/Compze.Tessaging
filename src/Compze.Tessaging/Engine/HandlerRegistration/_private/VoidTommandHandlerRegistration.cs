using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

sealed class VoidTommandHandlerRegistration
{
   internal VoidTommandHandlerRegistration(TessageHandler<ITommand, IUnitOfWorkResolver> handler, bool isDeferred, InboxHandlingChoices inboxHandling)
   {
      Handler = handler;
      IsDeferred = isDeferred;
      InboxHandling = inboxHandling;
   }

   internal TessageHandler<ITommand, IUnitOfWorkResolver> Handler { get; }

   internal bool IsDeferred { get; }

   internal InboxHandlingChoices InboxHandling { get; }
}
