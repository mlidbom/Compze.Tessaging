using Compze.Tessaging.Administration;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>Describes why an endpoint gives up on a tommand. Passed to<br/>
/// <see cref="TommandExecutionPolicy{TTommand}.OnGivingUp"/>.</summary>
public interface IGivingUpContext
{
   ///<summary>What the last handling attempt failed with.</summary>
   HandlingFailure Failure { get; }

   ///<summary>The endpoint's clock: the <see cref="System.TimeProvider"/> in its container. Use it for a time in<br/>
   /// the result, so that a test can control it.</summary>
   TimeProvider TimeProvider { get; }
}
