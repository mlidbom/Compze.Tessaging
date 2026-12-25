namespace Compze.Tessaging.Typermedia;

///<summary>The caller cancelled its own navigation. A false <see cref="MayHaveExecuted"/> means that repeating this<br/>
/// attempt cannot duplicate its handler's work.</summary>
public sealed class RemoteCallCanceledException : OperationCanceledException
{
   public bool MayHaveExecuted { get; }

   internal RemoteCallCanceledException(bool mayHaveExecuted, CancellationToken callerToken)
      : base(mayHaveExecuted ? "The caller cancelled a request that may have executed." : "The caller cancelled before the request was sent.", callerToken)
      => MayHaveExecuted = mayHaveExecuted;
}
