using Compze.Tessaging.Validation._internal;
using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.Routing;
using JetBrains.Annotations;
using Compze.UnitOfWork;
using Compze.Internals.UnitOfWork;

namespace Compze.Tessaging.TessageBus._private;

static class UnitOfWorkTeventPublisherRegistrar
{
   public static IComponentRegistrar UnitOfWorkTeventPublisher(this IComponentRegistrar registrar)
      => registrar.Register(_private.UnitOfWorkTeventPublisher.RegisterWith);
}

[UsedImplicitly] partial class UnitOfWorkTeventPublisher : IUnitOfWorkTeventPublisher
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Scoped.For<IUnitOfWorkTeventPublisher>()
                                  .CreatedBy((TessageHandlerExecutor executor, UnitOfWorkAdmission admission, TeventObservationDispatcher observationDispatcher, IComponentSet<IExactlyOnceTeventDeliveryLeg> exactlyOnceDeliveryLegs, IComponentSet<IBestEffortTeventDeliveryLeg> bestEffortDeliveryLegs, TeventTypeClosures teventTypeClosures, IScopeResolver scopeResolver)
                                                => new UnitOfWorkTeventPublisher(executor, admission, observationDispatcher, exactlyOnceDeliveryLegs, bestEffortDeliveryLegs, teventTypeClosures, scopeResolver)))
                  .Register(TeventTypeClosures.RegisterWith);

   readonly TessageHandlerExecutor _executor;
   readonly UnitOfWorkAdmission _admission;
   readonly TeventObservationDispatcher _observationDispatcher;
   readonly IExactlyOnceTeventDeliveryLeg? _exactlyOnceDeliveryLeg;
   readonly IBestEffortTeventDeliveryLeg? _bestEffortDeliveryLeg;
   readonly TeventTypeClosures _teventTypeClosures;
   readonly IScopeResolver _scopeResolver;

   UnitOfWorkTeventPublisher(TessageHandlerExecutor executor, UnitOfWorkAdmission admission, TeventObservationDispatcher observationDispatcher, IEnumerable<IExactlyOnceTeventDeliveryLeg> exactlyOnceDeliveryLegs, IEnumerable<IBestEffortTeventDeliveryLeg> bestEffortDeliveryLegs, TeventTypeClosures teventTypeClosures, IScopeResolver scopeResolver)
   {
      _executor = executor;
      _admission = admission;
      _observationDispatcher = observationDispatcher;
      _exactlyOnceDeliveryLeg = exactlyOnceDeliveryLegs.SingleOrDefault();
      _bestEffortDeliveryLeg = bestEffortDeliveryLegs.SingleOrDefault();
      _teventTypeClosures = teventTypeClosures;
      _scopeResolver = scopeResolver;
   }

   public void Publish(ITevent tevent)
   {
      var wrappedTevent = PublisherTevent.WrapIfNeeded(tevent); //Tevents are routed by the type of the wrapper, which identifies the publisher.
      var unitOfWork = AdmitPublishingUnitOfWork(wrappedTevent);
      var remoteDelivery = FindRemoteDelivery(wrappedTevent);
      EnqueueForObservationOnCommit(unitOfWork, wrappedTevent);
      _executor.ExecuteTeventHandlers(wrappedTevent, unitOfWork, SynchronousCall.Publish);
      remoteDelivery?.Deliver();
   }

   public async Task PublishAsync(ITevent tevent, CancellationToken cancellationToken = default)
   {
      var wrappedTevent = PublisherTevent.WrapIfNeeded(tevent); //Tevents are routed by the type of the wrapper, which identifies the publisher.
      var unitOfWork = AdmitPublishingUnitOfWork(wrappedTevent);
      var remoteDelivery = FindRemoteDelivery(wrappedTevent);
      EnqueueForObservationOnCommit(unitOfWork, wrappedTevent);
      await _executor.ExecuteTeventHandlersAsync(wrappedTevent, unitOfWork, cancellationToken).caf();
      if(remoteDelivery != null) await remoteDelivery.DeliverAsync(cancellationToken).caf();
   }

   IUnitOfWorkResolver AdmitPublishingUnitOfWork(IPublisherTevent<ITevent> wrappedTevent)
   {
      State.Assert(Transaction.Current != null,
                   () => $"{nameof(IUnitOfWorkTeventPublisher)} publishes within the caller's unit of work, but there is no ambient transaction, and so no unit of work. Run the caller through ExecuteUnitOfWork, or use {nameof(IIndependentTeventPublisher)}, which publishes each tevent in its own unit of work.");
      var unitOfWork = IUnitOfWorkResolver.JoinAmbientTransaction(_scopeResolver);
      _admission.Admit(unitOfWork, wrappedTevent.Tevent);
      return unitOfWork;
   }

   void EnqueueForObservationOnCommit(IUnitOfWorkResolver unitOfWork, IPublisherTevent<ITevent> wrappedTevent)
   {
      TessageInspector.AssertValidToExecuteLocally(wrappedTevent);
      _observationDispatcher.EnqueueOnCommit(unitOfWork, wrappedTevent);
   }

   RemoteDelivery? FindRemoteDelivery(IPublisherTevent<ITevent> wrappedTevent)
   {
      switch(wrappedTevent)
      {
         case IPublisherTevent<IExactlyOnceTevent> exactlyOnceTevent:
            if(_exactlyOnceDeliveryLeg is not {} exactlyOnceDeliveryLeg)
               return AssertInProcessOnlyAndSkipRemoteDelivery(exactlyOnceTevent.Tevent, unwiredLeg: "exactly-once delivery (supported only by exactly-once endpoints)");
            AssertValidForRemotePublication(exactlyOnceTevent);
            return new RemoteDelivery.ExactlyOnce(exactlyOnceDeliveryLeg, exactlyOnceTevent);
         case IPublisherTevent<IRemotableTevent> bestEffortTevent:
            if(_bestEffortDeliveryLeg is not {} bestEffortDeliveryLeg)
               return AssertInProcessOnlyAndSkipRemoteDelivery(bestEffortTevent.Tevent, unwiredLeg: "best-effort delivery (supported by best-effort and exactly-once endpoints)");
            AssertValidForRemotePublication(bestEffortTevent);
            return new RemoteDelivery.BestEffort(bestEffortDeliveryLeg, bestEffortTevent);
         default:
            return null; //The tevent's type isn't remotable, so it is delivered only within this endpoint.
      }
   }

   void AssertValidForRemotePublication(IPublisherTevent<IRemotableTevent> wrappedTevent)
   {
      TessageInspector.AssertValidToSendRemote(wrappedTevent.Tevent);
      _teventTypeClosures.AssertTypeClosureMapped(wrappedTevent.GetType());
   }

   RemoteDelivery? AssertInProcessOnlyAndSkipRemoteDelivery(ITevent tevent, string unwiredLeg)
   {
      State.Assert(_exactlyOnceDeliveryLeg == null && _bestEffortDeliveryLeg == null,
                   $"{tevent.GetType().FullName} cannot be published by this endpoint. Its type requires {unwiredLeg}, which this endpoint does not support. Declare an endpoint that supports it, or publish a tevent whose type does not require it.");
      return null;
   }
}
