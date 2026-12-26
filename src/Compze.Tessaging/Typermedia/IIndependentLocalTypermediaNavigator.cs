
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia;

///<summary>Executes strictly local tueries and tommands from code that runs outside any unit of work. Each tommand<br/>
/// runs in a unit of work of its own, and each tuery in a scope of its own. A singleton, so an application's<br/>
/// classes can take it as a constructor dependency.</summary>
///<remarks>
/// <para>A call inside a transaction throws an <see cref="InvalidOperationException"/>. Use<br/>
/// <see cref="ILocalTypermediaNavigatorSession"/> there.</para>
/// <para><c>Execute</c> can run only a synchronous handler: it throws an <see cref="InvalidOperationException"/>,<br/>
/// before the handler runs, if the handler is asynchronous. <c>ExecuteAsync</c> can run both.</para>
/// <para>The cancellation token is passed to the handler. If it is cancelled before a tommand's handler has<br/>
/// returned, the unit of work rolls back, even if the handler ignored the token. A cancelled call throws an<br/>
/// <see cref="OperationCanceledException"/>.</para>
/// <para>Once the endpoint or the LocalTessagingEngine has begun to reject units of work as it stops, a tommand<br/>
/// throws an <see cref="InvalidOperationException"/>. A tuery can still be executed. See<br/>
/// <see cref="Endpoints.IEndpoint.StopAsync"/> and <see cref="Engine.ILocalTessagingEngine.StopAsync"/>.</para>
///</remarks>
public interface IIndependentLocalTypermediaNavigator
{
   ///<summary>Executes <paramref name="tuery"/> in a scope of its own, without a transaction, and returns its<br/>
   /// result.</summary>
   TResult Execute<TTuery, TResult>(IStrictlyLocalTuery<TTuery, TResult> tuery, CancellationToken cancellationToken = default) where TTuery : IStrictlyLocalTuery<TTuery, TResult> where TResult : class;

   ///<summary>Executes <paramref name="tommand"/> in a unit of work of its own, and returns its result. The unit<br/>
   /// of work has committed when this method returns.</summary>
   TResult Execute<TResult>(IStrictlyLocalTommand<TResult> tommand, CancellationToken cancellationToken = default) where TResult : class;

   ///<summary>Executes <paramref name="tommand"/> in a unit of work of its own, which has committed when this<br/>
   /// method returns.</summary>
   void Execute(IStrictlyLocalTommand tommand, CancellationToken cancellationToken = default);

   ///<summary>Executes <paramref name="tuery"/> as <see cref="Execute{TTuery,TResult}"/> does, without blocking a<br/>
   /// thread while the handler awaits.</summary>
   Task<TResult> ExecuteAsync<TTuery, TResult>(IStrictlyLocalTuery<TTuery, TResult> tuery, CancellationToken cancellationToken = default) where TTuery : IStrictlyLocalTuery<TTuery, TResult> where TResult : class;

   ///<summary>Executes <paramref name="tommand"/> as<br/>
   /// <see cref="Execute{TResult}(IStrictlyLocalTommand{TResult},CancellationToken)"/> does, without blocking a<br/>
   /// thread while the handler awaits. The commit itself is synchronous.</summary>
   Task<TResult> ExecuteAsync<TResult>(IStrictlyLocalTommand<TResult> tommand, CancellationToken cancellationToken = default) where TResult : class;

   ///<summary>Executes <paramref name="tommand"/> as<br/>
   /// <see cref="Execute(IStrictlyLocalTommand,CancellationToken)"/> does, without blocking a thread while the<br/>
   /// handler awaits. The commit itself is synchronous.</summary>
   Task ExecuteAsync(IStrictlyLocalTommand tommand, CancellationToken cancellationToken = default);
}
