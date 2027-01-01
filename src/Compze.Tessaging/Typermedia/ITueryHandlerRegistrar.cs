using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia;

///<summary>Registers tuery handlers.</summary>
///<remarks>
/// <para>A handler must only read. The handler of a remotable tuery can run more than once for one call, even at<br/>
/// the same time: the caller sends the tuery again if it loses the connection before the result arrives, or if the<br/>
/// endpoint cancels the tuery because it hands over to its successor.</para>
/// <para>For a strictly local tuery, a handler's token is the one that the caller passed to the navigator. For a<br/>
/// remotable tuery, it is cancelled at the call's deadline, when the caller cancels or disconnects, when the<br/>
/// endpoint's stop is forced, and when the endpoint hands over to its successor<br/>
/// (<see cref="Endpoints.IEndpoint.HandOverToSuccessorAsync"/>).</para>
/// <para>A handler that can run for more than a second must observe its token. Otherwise, a handover waits until<br/>
/// the handler has ended, or until the stop is forced after 30 seconds.</para>
///</remarks>
public interface ITueryHandlerRegistrar
{
   ///<summary>Registers the handler of <typeparamref name="TTuery"/>. The handler runs in a scope, without a<br/>
   /// transaction. A tuery type can have only one handler.</summary>
   ITueryHandlerRegistrar ForTuery<TTuery, TResult>(Func<TTuery, IScopeResolver, CancellationToken, Task<TResult>> handler) where TTuery : ITuery<TResult> where TResult : class;

   ///<summary>Registers a handler that does not need the cancellation token.</summary>
   ITueryHandlerRegistrar ForTuery<TTuery, TResult>(Func<TTuery, IScopeResolver, Task<TResult>> handler) where TTuery : ITuery<TResult> where TResult : class
      => ForTuery<TTuery, TResult>((tuery, scope, _) => handler(tuery, scope));

   ///<summary>Registers a synchronous handler. Synchronous calls in the same process, such as<br/>
   /// <see cref="ILocalTypermediaNavigatorSession.Execute{TTuery,TResult}"/>, can run only synchronous handlers.</summary>
   ITueryHandlerRegistrar ForTuery<TTuery, TResult>(Func<TTuery, IScopeResolver, TResult> handler) where TTuery : ITuery<TResult> where TResult : class;

   internal ITueryHandlerRegistrar Register<TTuery, TResult>(TessageHandlerWithResult<TTuery, IScopeResolver, TResult> handler) where TTuery : ITuery<TResult> where TResult : class;
}
