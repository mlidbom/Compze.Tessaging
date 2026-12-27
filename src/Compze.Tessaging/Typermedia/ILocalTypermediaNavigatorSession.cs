
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia;

///<summary>Executes strictly local tueries and tommands in the caller's scope and unit of work. Use<br/>
/// <see cref="IIndependentLocalTypermediaNavigator"/> in code that runs outside any scope, and<br/>
/// <see cref="IRemotableTypermediaNavigator"/> for remotable tueries and tommands.</summary>
///<remarks><c>Execute</c> can run only a synchronous handler: it throws an<br/>
/// <see cref="InvalidOperationException"/>, before the handler runs, if the handler is asynchronous.<br/>
/// <c>ExecuteAsync</c> can run both. The cancellation token is passed to the handler. If it is already cancelled,<br/>
/// the handler does not run, and the call throws an <see cref="OperationCanceledException"/>.</remarks>
public interface ILocalTypermediaNavigatorSession
{
   ///<summary>Executes <paramref name="tuery"/> in the caller's scope, and returns its result. In a transaction,<br/>
   /// the handler sees what the caller has written.</summary>
   TResult Execute<TTuery, TResult>(IStrictlyLocalTuery<TTuery, TResult> tuery, CancellationToken cancellationToken = default) where TTuery : IStrictlyLocalTuery<TTuery, TResult> where TResult : class;

   ///<summary>Executes <paramref name="tommand"/> in the caller's unit of work, and returns its result. The<br/>
   /// handler's changes commit or roll back with the unit of work. Throws if there is no ambient transaction.</summary>
   TResult Execute<TResult>(IStrictlyLocalTommand<TResult> tommand, CancellationToken cancellationToken = default) where TResult : class;

   ///<summary>Executes <paramref name="tommand"/> in the caller's unit of work. The handler's changes commit or<br/>
   /// roll back with the unit of work. Throws if there is no ambient transaction.</summary>
   void Execute(IStrictlyLocalTommand tommand, CancellationToken cancellationToken = default);

   ///<summary>Executes <paramref name="tuery"/> as <see cref="Execute{TTuery,TResult}"/> does, without blocking a<br/>
   /// thread while the handler awaits.</summary>
   Task<TResult> ExecuteAsync<TTuery, TResult>(IStrictlyLocalTuery<TTuery, TResult> tuery, CancellationToken cancellationToken = default) where TTuery : IStrictlyLocalTuery<TTuery, TResult> where TResult : class;

   ///<summary>Executes <paramref name="tommand"/> as<br/>
   /// <see cref="Execute{TResult}(IStrictlyLocalTommand{TResult},CancellationToken)"/> does, without blocking a<br/>
   /// thread while the handler awaits.</summary>
   Task<TResult> ExecuteAsync<TResult>(IStrictlyLocalTommand<TResult> tommand, CancellationToken cancellationToken = default) where TResult : class;

   ///<summary>Executes <paramref name="tommand"/> as<br/>
   /// <see cref="Execute(IStrictlyLocalTommand,CancellationToken)"/> does, without blocking a thread while the<br/>
   /// handler awaits.</summary>
   Task ExecuteAsync(IStrictlyLocalTommand tommand, CancellationToken cancellationToken = default);
}
