using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia;

///<summary>Registers tuery handlers.</summary>
///<remarks>
/// <para>A handler must only read. The handler of a remotable tuery can run twice for one call, even at the same<br/>
/// time: the caller sends the tuery once more if it loses the connection before the result arrives.</para>
/// <para>For a strictly local tuery, a handler's token is the one that the caller passed to the navigator. For a<br/>
/// remotable tuery, it is cancelled at the call's deadline, when the caller cancels or disconnects, and when the<br/>
/// endpoint's stop is forced.</para>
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
