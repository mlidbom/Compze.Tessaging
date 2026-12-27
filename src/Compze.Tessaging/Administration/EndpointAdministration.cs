using Compze.Abstractions;
using Compze.Tessaging.Administration._private;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Administration;

///<summary>The tueries that an endpoint's administration API begins with. Get their results through an<br/>
/// <see cref="IAdministrationNavigator"/>. They can be used for any endpoint.</summary>
public static class EndpointAdministration
{
   ///<summary>Gets the first page of the tessages that the endpoint has marked failed, the earliest first. Empty<br/>
   /// for a best-effort endpoint, which has no inbox.</summary>
   public static IAdministrationTuery<FailedTessagesPage> FailedTessages { get; } = new ListFailedTessagesTuery(FailedTessagesCursor.First);

   ///<summary>Gets the first page of the tessages that were marked failed at or after <paramref name="time"/>, the<br/>
   /// earliest first.</summary>
   ///<remarks>Do not use it to poll for new failures from the last one seen: a mark with an earlier time can be<br/>
   /// committed later, and would be missed. Observe <see cref="ITessageMarkedFailed"/> instead, and read from<br/>
   /// <see cref="IAdministrationTeventsDropped.EarliestDroppedAt"/> when tevents have been dropped.</remarks>
   public static IAdministrationTuery<FailedTessagesPage> FailedTessagesMarkedSince(DateTimeOffset time) =>
      new ListFailedTessagesTuery(FailedTessagesCursor.StartAtMarkedTime(time.UtcDateTime));

   ///<summary>Gets the first page of the failed tessages of type <typeparamref name="TTessage"/> or a derived<br/>
   /// type, each with the deserialized tessage. For a tevent, the type is that of the tevent itself, not of its<br/>
   /// wrapper.</summary>
   ///<remarks>If the endpoint cannot deserialize a matching tessage, the page cannot be read.<br/>
   /// <see cref="FailedTessages"/> still returns that tessage. A tessage whose type no longer exists in the<br/>
   /// endpoint's code is returned only by <see cref="FailedTessages"/>, <see cref="FailedTessagesMarkedSince"/><br/>
   /// and <see cref="FailedTessageWithId"/>.</remarks>
   ///<param name="markedSince">Returns only tessages that were marked failed at or after this time. Null returns<br/>
   /// all. Do not use it to poll: see <see cref="FailedTessagesMarkedSince"/>.</param>
   public static IAdministrationTuery<FailedTessagesPage<TTessage>> FailedTessagesOf<TTessage>(DateTimeOffset? markedSince = null) where TTessage : ITessage =>
      new ListFailedTessagesTuery<TTessage>(markedSince is {} time ? FailedTessagesCursor.StartAtMarkedTime(time.UtcDateTime) : FailedTessagesCursor.First);

   ///<summary>Gets the tessage with the id <paramref name="id"/>. The result is <c>None</c> if it is not marked<br/>
   /// failed.</summary>
   public static IAdministrationTuery<Option<FailedTessageResource>> FailedTessageWithId(TessageId id) => new TryGetFailedTessageTuery(id);

   ///<summary>Gets the tessage with the id <paramref name="id"/>, deserialized. The result is <c>None</c> if it is<br/>
   /// not marked failed, or is not of type <typeparamref name="TTessage"/> or a derived type. For a tevent, the<br/>
   /// type is that of the tevent itself, not of its wrapper.</summary>
   public static IAdministrationTuery<Option<FailedTessageResource<TTessage>>> FailedTessageWithId<TTessage>(TessageId id) where TTessage : ITessage =>
      new TryGetFailedTessageTuery<TTessage>(id);
}
