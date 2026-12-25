using System.Reflection;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Administration._private.Tevents;

class TessageHandlingAttemptFailed : ITessageHandlingAttemptFailed
{
   internal static ITessageHandlingAttemptFailed Create(EndpointId endpoint, FailingTessage tessage, Exception failure)
   {
      var untyped = new TessageHandlingAttemptFailed(endpoint, tessage, HandlingFailure.FromException(failure));
      return tessage.Tessage is {} deserialized ? TypedAdministrationTeventFactory.Create<ITessageHandlingAttemptFailed>(typeof(TessageHandlingAttemptFailed<>), untyped, deserialized) : untyped;
   }

   TessageHandlingAttemptFailed(EndpointId endpoint, FailingTessage tessage, HandlingFailure failure)
   {
      Endpoint = endpoint;
      TessageId = tessage.Id;
      Sender = tessage.Sender;
      TessageTypeName = tessage.TypeName;
      FailedHandlingAttempts = tessage.FailedHandlingAttempts;
      FailingDuration = tessage.FailingDuration;
      Failure = failure;
   }

   protected TessageHandlingAttemptFailed(TessageHandlingAttemptFailed untyped)
   {
      Endpoint = untyped.Endpoint;
      TessageId = untyped.TessageId;
      Sender = untyped.Sender;
      TessageTypeName = untyped.TessageTypeName;
      FailedHandlingAttempts = untyped.FailedHandlingAttempts;
      FailingDuration = untyped.FailingDuration;
      Failure = untyped.Failure;
   }

   public EndpointId Endpoint { get; }
   public TessageId TessageId { get; }
   public EndpointId Sender { get; }
   public string TessageTypeName { get; }
   public int FailedHandlingAttempts { get; }
   public TimeSpan FailingDuration { get; }
   public HandlingFailure Failure { get; }
}

sealed class TessageHandlingAttemptFailed<TTessage> : TessageHandlingAttemptFailed, ITessageHandlingAttemptFailed<TTessage> where TTessage : ITessage
{
   internal TessageHandlingAttemptFailed(TessageHandlingAttemptFailed untyped, TTessage tessage) : base(untyped) => Tessage = tessage;

   public TTessage Tessage { get; }
}

class TessageMarkedFailed : ITessageMarkedFailed
{
   internal static ITessageMarkedFailed Create(EndpointId endpoint, FailingTessage tessage, DateTime markedFailedUtc, Exception lastFailure) =>
      Create(endpoint, tessage, markedFailedUtc, HandlingFailure.FromException(lastFailure));

   internal static ITessageMarkedFailed Create(EndpointId endpoint, FailingTessage tessage, DateTime markedFailedUtc, HandlingFailure lastFailure)
   {
      var untyped = new TessageMarkedFailed(endpoint, tessage, markedFailedUtc, lastFailure);
      return tessage.Tessage is {} deserialized ? TypedAdministrationTeventFactory.Create<ITessageMarkedFailed>(typeof(TessageMarkedFailed<>), untyped, deserialized) : untyped;
   }

   TessageMarkedFailed(EndpointId endpoint, FailingTessage tessage, DateTime markedFailedUtc, HandlingFailure lastFailure)
   {
      Endpoint = endpoint;
      TessageId = tessage.Id;
      Sender = tessage.Sender;
      TessageTypeName = tessage.TypeName;
      FailedHandlingAttempts = tessage.FailedHandlingAttempts;
      FailingDuration = tessage.FailingDuration;
      MarkedFailedAt = markedFailedUtc;
      LastFailure = lastFailure;
   }

   protected TessageMarkedFailed(TessageMarkedFailed untyped)
   {
      Endpoint = untyped.Endpoint;
      TessageId = untyped.TessageId;
      Sender = untyped.Sender;
      TessageTypeName = untyped.TessageTypeName;
      FailedHandlingAttempts = untyped.FailedHandlingAttempts;
      FailingDuration = untyped.FailingDuration;
      MarkedFailedAt = untyped.MarkedFailedAt;
      LastFailure = untyped.LastFailure;
   }

   public EndpointId Endpoint { get; }
   public TessageId TessageId { get; }
   public EndpointId Sender { get; }
   public string TessageTypeName { get; }
   public int FailedHandlingAttempts { get; }
   public TimeSpan FailingDuration { get; }
   public DateTimeOffset MarkedFailedAt { get; }
   public HandlingFailure LastFailure { get; }
}

sealed class TessageMarkedFailed<TTessage> : TessageMarkedFailed, ITessageMarkedFailed<TTessage> where TTessage : ITessage
{
   internal TessageMarkedFailed(TessageMarkedFailed untyped, TTessage tessage) : base(untyped) => Tessage = tessage;

   public TTessage Tessage { get; }
}

sealed class AdministrationTeventsDropped(EndpointId endpoint, DateTime earliestDroppedUtc) : IAdministrationTeventsDropped
{
   public EndpointId Endpoint { get; } = endpoint;
   public DateTimeOffset EarliestDroppedAt { get; } = earliestDroppedUtc;
}

static class TypedAdministrationTeventFactory
{
   internal static TTevent Create<TTevent>(Type typedTeventDefinition, TTevent untyped, ITessage tessage) where TTevent : IAdministrationTevent =>
      (TTevent)Activator.CreateInstance(typedTeventDefinition.MakeGenericType(tessage.GetType()),
                                        BindingFlags.Instance | BindingFlags.NonPublic,
                                        binder: null,
                                        args: [untyped, tessage],
                                        culture: null)._assert().NotNull();
}
