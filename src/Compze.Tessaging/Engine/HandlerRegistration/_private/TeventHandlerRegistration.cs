using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Validation._internal;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine.HandlerRegistration._private;

sealed class TeventHandlerRegistration
{
   readonly Type _subscribedWrapperType;

   TeventHandlerRegistration(Type subscribedTeventType, TessageHandler<ITevent, IUnitOfWorkResolver> handler, InboxHandlingChoices inboxHandling)
   {
      SubscribedTeventType = subscribedTeventType;
      _subscribedWrapperType = PublisherTevent.GetWrapperInterfaceType(subscribedTeventType);
      Handler = handler;
      InboxHandling = inboxHandling;
   }

   internal static TeventHandlerRegistration Create<TTevent>(TessageHandler<TTevent, IUnitOfWorkResolver> handler, InboxHandlingChoices inboxHandling) where TTevent : ITevent
   {
      TessageInspector.AssertValidForSubscription<TTevent>();
      return new TeventHandlerRegistration(typeof(TTevent),
                                           typeof(TTevent).Is<IPublisherTevent<ITevent>>()
                                              ? handler.Adapt<ITevent>(wrappedTevent => (TTevent)wrappedTevent)
                                              : handler.Adapt<ITevent>(wrappedTevent => (TTevent)((IPublisherTevent<ITevent>)wrappedTevent).Tevent),
                                           inboxHandling);
   }

   internal Type SubscribedTeventType { get; }

   internal TessageHandler<ITevent, IUnitOfWorkResolver> Handler { get; }

   internal InboxHandlingChoices InboxHandling { get; }

   internal bool IsMatchingWrapperType(Type wrapperTeventType) => _subscribedWrapperType.IsAssignableFrom(wrapperTeventType);
}
