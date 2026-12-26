using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>Decides, after each failed handling attempt, whether a tommand is attempted again. Implement it when a<br/>
/// <see cref="Endpoints.ExactlyOnce.RetryPolicy"/> is not sufficient.</summary>
///<remarks>It can be called again for the same failure after a crash, so it must return the same decision and have<br/>
/// no side effects.</remarks>
public interface IRetryPolicy<in TTommand> where TTommand : IAtLeastOnceTommand
{
   ITommandRetryDecision Decide(TTommand tommand, IFailedTommandHandlingAttempt failedAttempt);
}
