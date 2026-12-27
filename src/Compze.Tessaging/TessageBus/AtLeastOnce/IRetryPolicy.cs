using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>Decides, after each failed handling attempt, whether a tommand is attempted again. Implement it when a<br/>
/// <see cref="Endpoints.ExactlyOnce.RetryPolicy"/> is not sufficient.</summary>
///<remarks>It can be called again for the same failure after a crash, so it must return the same decision and have<br/>
/// no side effects.</remarks>
public interface IRetryPolicy<in TTommand> where TTommand : IAtLeastOnceTommand
{
   ///<summary>Decides whether <paramref name="tommand"/> is attempted again after<br/>
   /// <paramref name="failedAttempt"/>. Return <see cref="ITommandRetryDecision.RetryAfter"/> or<br/>
   /// <see cref="ITommandRetryDecision.GiveUp"/>.</summary>
   ITommandRetryDecision Decide(TTommand tommand, IFailedTommandHandlingAttempt failedAttempt);
}
