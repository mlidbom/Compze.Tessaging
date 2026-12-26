using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Administration;

///<summary>A tevent that an endpoint publishes about itself. Only observers registered with an<br/>
/// <see cref="IAdministrationTeventObservationRegistrar"/> get it. Only Compze publishes them.</summary>
///<remarks>It is not an <see cref="ITevent"/>. Unlike the tevents of an application, it can report a unit of work<br/>
/// that rolled back. An observer gets each tevent at most once, and can miss it: see<br/>
/// <see cref="IAdministrationTeventsDropped"/>.</remarks>
public interface IAdministrationTevent
{
   ///<summary>The endpoint that published the tevent.</summary>
   EndpointId Endpoint { get; }
}

///<summary>An attempt to handle a tessage failed. If the handler ran in a unit of work, that rolled back. The<br/>
/// tessage is then retried, or marked failed (<see cref="ITessageMarkedFailed"/>).</summary>
///<remarks>It is published once for each failed attempt, and not again after a restart.</remarks>
public interface ITessageHandlingAttemptFailed : IAdministrationTevent
{
   ///<summary>The id of the tessage.</summary>
   TessageId TessageId { get; }

   ///<summary>The endpoint that sent the tessage. It is <see cref="IAdministrationTevent.Endpoint"/> for a tessage<br/>
   /// that the endpoint sent itself.</summary>
   EndpointId Sender { get; }

   ///<summary>The full name of the tessage's type.</summary>
   string TessageTypeName { get; }

   ///<summary>How many attempts to handle the tessage have failed, including this one, and those before a restart<br/>
   /// or a retry.</summary>
   int FailedHandlingAttempts { get; }

   ///<summary>How long the handling has been failing, since the first failed attempt or since the tessage was<br/>
   /// retried.</summary>
   TimeSpan FailingDuration { get; }

   ///<summary>What the attempt failed with.</summary>
   HandlingFailure Failure { get; }
}

///<summary>An <see cref="ITessageHandlingAttemptFailed"/> with the tessage. Observe it to get only the failures of<br/>
/// tessages of type <typeparamref name="TTessage"/>.</summary>
///<remarks>If the endpoint could not deserialize the tessage, only an <see cref="ITessageHandlingAttemptFailed"/><br/>
/// is published.</remarks>
public interface ITessageHandlingAttemptFailed<out TTessage> : ITessageHandlingAttemptFailed where TTessage : ITessage
{
   ///<summary>The tessage. For a tevent, the tevent itself, without its wrapper.</summary>
   TTessage Tessage { get; }
}

///<summary>The endpoint marked a tessage failed: its <see cref="Endpoints.ExactlyOnce.RetryPolicy"/> gave up on<br/>
/// it, or the endpoint cannot deserialize it. The endpoint does not handle it again until it is retried with<br/>
/// <see cref="FailedTessageResource.Retry"/>.</summary>
///<remarks>It is published once the mark has been committed, so an observer can retry the tessage. It is published<br/>
/// again after each start of the endpoint, for every tessage that is still marked failed. So an observer must be<br/>
/// able to handle the same mark more than once.</remarks>
public interface ITessageMarkedFailed : IAdministrationTevent
{
   ///<summary>The id of the tessage.</summary>
   TessageId TessageId { get; }

   ///<summary>The endpoint that sent the tessage. It is <see cref="IAdministrationTevent.Endpoint"/> for a tessage<br/>
   /// that the endpoint sent itself.</summary>
   EndpointId Sender { get; }

   ///<summary>The full name of the tessage's type. If the type no longer exists in the endpoint's code, the last<br/>
   /// name it had.</summary>
   string TessageTypeName { get; }

   ///<summary>How many attempts to handle the tessage have failed, including those before a restart or a retry.</summary>
   int FailedHandlingAttempts { get; }

   ///<summary>How long the handling had been failing when the endpoint's retry policy gave up.</summary>
   TimeSpan FailingDuration { get; }

   ///<summary>When the tessage was marked failed.</summary>
   DateTimeOffset MarkedFailedAt { get; }

   ///<summary>What the last handling attempt failed with.</summary>
   HandlingFailure LastFailure { get; }
}

///<summary>An <see cref="ITessageMarkedFailed"/> with the tessage. Observe it to get only the failures of tessages<br/>
/// of type <typeparamref name="TTessage"/>.</summary>
///<remarks>If the endpoint cannot deserialize the tessage, or its type no longer exists in the endpoint's code,<br/>
/// only an <see cref="ITessageMarkedFailed"/> is published.</remarks>
public interface ITessageMarkedFailed<out TTessage> : ITessageMarkedFailed where TTessage : ITessage
{
   ///<summary>The tessage. For a tevent, the tevent itself, without its wrapper.</summary>
   TTessage Tessage { get; }
}

///<summary>Administration tevents were dropped, because the queue of an observer or of the endpoint was full. An<br/>
/// observer that builds state from administration tevents must read the state again, such as with<br/>
/// <see cref="EndpointAdministration.FailedTessagesMarkedSince"/>.</summary>
public interface IAdministrationTeventsDropped : IAdministrationTevent
{
   ///<summary>The time from which to read again, with<br/>
   /// <see cref="EndpointAdministration.FailedTessagesMarkedSince"/> or<br/>
   /// <see cref="EndpointAdministration.FailedTessagesOf{TTessage}"/>: the earliest time of the dropped tevents.<br/>
   /// For an <see cref="ITessageMarkedFailed"/>, that is its <see cref="ITessageMarkedFailed.MarkedFailedAt"/>.</summary>
   DateTimeOffset EarliestDroppedAt { get; }
}
