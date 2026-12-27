namespace Compze.Tessaging.Typermedia;

///<summary>Thrown when the caller cancels a remotable tuery or typermedia tommand. If<br/>
/// <see cref="MayHaveExecuted"/> is false, the call can safely be made again.</summary>
public sealed class RemoteCallCanceledException : OperationCanceledException
{
   ///<summary>Whether the tuery or tommand may have been executed.</summary>
   public bool MayHaveExecuted { get; }

   internal RemoteCallCanceledException(bool mayHaveExecuted, CancellationToken callerToken)
      : base(mayHaveExecuted ? "The caller cancelled a request that may have executed." : "The caller cancelled before the request was sent.", callerToken)
      => MayHaveExecuted = mayHaveExecuted;
}
