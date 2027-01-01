
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia;

///<summary>Gets the results of remotable tueries, and posts remotable typermedia tommands. Each is executed by the<br/>
/// endpoint that handles its type, which can be the calling endpoint itself. A singleton, so an application's<br/>
/// classes can take it as a constructor dependency.</summary>
///<remarks>
/// <para>A call waits until an endpoint that handles its type is connected, also while a restarted endpoint is<br/>
/// away. When the handler-availability timeout of the calling endpoint or client expires, the call throws:</para>
/// <list type="bullet">
/// <item><description>a <see cref="HandlerUnavailableException"/>, if the endpoint that handles the type<br/>
/// is known but not available;</description></item>
/// <item><description>a <see cref="Client.NoHandlerForTypermediaTypeException"/>, if no endpoint that<br/>
/// handles the type has been discovered;</description></item>
/// <item><description>a <see cref="Client.MultipleHandlersForTypermediaTypeException"/>, if several<br/>
/// connected endpoints handle the type, and the tessage is not an<br/>
/// <see cref="IEndpointAddressedTypermediaTessage"/>.</description></item>
/// </list>
/// <para>A call also has a deadline, which includes that wait: five minutes, unless you pass another. When it<br/>
/// expires, the call throws a <see cref="TessageNotExecutedException"/> or a<br/>
/// <see cref="TessageOutcomeUnknownException"/>, with a <see cref="TimeoutException"/> as its inner exception.<br/>
/// Cancelling the token throws a <see cref="RemoteCallCanceledException"/>. A handler that throws causes a<br/>
/// <see cref="TessageHandlerFailedException"/>.</para>
/// <para>If the connection is lost before the result arrives, a tuery is sent once more. If the endpoint that<br/>
/// executes a tuery cancels it because it hands over to its successor, the tuery is sent to the successor. A<br/>
/// tommand that may have been executed is never sent again: the call throws a<br/>
/// <see cref="TessageOutcomeUnknownException"/>.</para>
/// <para>A call inside a transaction throws, since what it does could not be part of the transaction.</para>
/// <para>The synchronous methods block the calling thread, and need no thread-pool thread. If the calling endpoint<br/>
/// handles the type itself, they run its handler on the calling thread, and throw an<br/>
/// <see cref="InvalidOperationException"/> if the handler is asynchronous.</para>
///</remarks>
#pragma warning disable CA1068 // The caller's token precedes the optional deadline, as in Compze.Threading.
public interface IRemotableTypermediaNavigator
{
   internal TimeProvider Clock => TimeProvider.System;

   ///<summary>Posts <paramref name="tommand"/>. Completes when its handler has completed.</summary>
   Task PostAsync(IRemotableTypermediaTommand tommand, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null);
   ///<summary>Posts <paramref name="tommand"/> synchronously. Returns when its handler has completed.</summary>
   void Post(IRemotableTypermediaTommand tommand, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null);

   ///<summary>Posts <paramref name="typermediaTommand"/>, and returns its result.</summary>
   Task<TResult> PostAsync<TResult>(IRemotableTypermediaTommand<TResult> typermediaTommand, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) where TResult : class;
   ///<summary>Posts <paramref name="typermediaTommand"/> synchronously, and returns its result.</summary>
   TResult Post<TResult>(IRemotableTypermediaTommand<TResult> typermediaTommand, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) where TResult : class;

   ///<summary>Gets the result of <paramref name="tuery"/>.</summary>
   Task<TResult> GetAsync<TResult>(IRemotableTuery<TResult> tuery, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) where TResult : class;

   ///<summary>Gets the result of <paramref name="tuery"/> synchronously.</summary>
   TResult Get<TResult>(IRemotableTuery<TResult> tuery, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) where TResult : class;
}
