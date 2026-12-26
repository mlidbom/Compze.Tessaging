using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>The current handling attempt of a tommand. A nontransactional tommand handler can take it as a<br/>
/// parameter.</summary>
///<remarks>
/// <para><see cref="CancellationToken"/> is cancelled as soon as the endpoint begins to stop, and when<br/>
/// <see cref="TommandExecutionPolicy{TTommand}.HandlingAttemptTimeout"/> has passed. An attempt that is<br/>
/// interrupted by a stop does not count as failed. The tommand is attempted again after the endpoint's next start,<br/>
/// even if the handler completed.</para>
/// <para><see cref="PreviousAttemptWithoutOutcome"/> is not null if the previous attempt was interrupted, by a<br/>
/// crash or a stop. Its work outside the database may have been done.</para>
///</remarks>
public interface ITommandHandlingAttempt
{
   TommandHandlingAttemptId Id { get; }
   TommandHandlingAttemptId? PreviousAttemptWithoutOutcome { get; }
   CancellationToken CancellationToken { get; }
   ///<summary>Executes <paramref name="record"/> in a unit of work of its own, which has committed when this<br/>
   /// method returns. The change remains if the handling attempt then fails or is interrupted.</summary>
   void CommitRecord(IStrictlyLocalTommand record);
   Task CommitRecordAsync(IStrictlyLocalTommand record);
}
