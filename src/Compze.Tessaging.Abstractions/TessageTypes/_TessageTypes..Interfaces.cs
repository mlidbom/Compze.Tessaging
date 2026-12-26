

// ReSharper disable MemberCanBeInternal

using Compze.Tessaging.Endpoints;

#pragma warning disable CA1040 //We define a number of empty marker interfaces here that are vital for framework functionality
// ReSharper disable UnusedTypeParameter

namespace Compze.Tessaging.TessageTypes;

///<summary>A message that is routed to its handlers by its .NET type.</summary>
public interface ITessage;

///<summary>A tessage that reports that something has happened. It can have any number of handlers.</summary>
public interface ITevent : ITessage;

///<summary>A tessage that is handled by exactly one handler: a tommand or a tuery. Registering a second handler of<br/>
/// the same type in an endpoint throws.</summary>
public interface IExactlyOneReceiverTessage : ITessage;

///<summary>A tessage that tells its one handler to do something.</summary>
///<remarks>Sending or executing a tommand that is not valid according to its<br/>
/// <see cref="System.ComponentModel.DataAnnotations"/> attributes throws.</remarks>
public interface ITommand : IExactlyOneReceiverTessage;

//todo:review: Should the commented out type below exist?
//public interface IFireAndForgetTommand : ITommand;

//Transactional behavior marker interfaces
///<summary>A tessage that must be sent, published or executed inside a transaction. Without an ambient<br/>
/// transaction, that throws, and no handler runs.</summary>
///<remarks>Publishers, senders and navigators whose names begin with <c>IIndependent</c> create the transaction<br/>
/// themselves.</remarks>
public interface IMustBeSentTransactionally : ITessage;
///<summary>A tessage whose handler must run in a transaction. Registering a handler that runs outside any<br/>
/// transaction throws.</summary>
public interface IMustBeHandledTransactionally : ITessage;
///<summary>A tessage that must be both sent and handled in a transaction. See<br/>
/// <see cref="IMustBeSentTransactionally"/> and <see cref="IMustBeHandledTransactionally"/>.</summary>
public interface IMustBeSentAndHandledTransactionally : IMustBeSentTransactionally, IMustBeHandledTransactionally;
///<summary>A tessage that cannot be sent to an endpoint inside a transaction, because what the receiver does would<br/>
/// not be part of that transaction. <c>IRemotableTypermediaNavigator</c> throws a<br/>
/// <see cref="Validation.Exceptions.TransactionPolicyViolationException"/>, even if the calling endpoint handles<br/>
/// the tessage itself.</summary>
///<remarks>It does not apply to an <see cref="IStrictlyLocalTessage"/>, which is never sent to an endpoint and can<br/>
/// be executed inside a transaction.</remarks>
public interface ICannotBeSentRemotelyFromWithinTransaction : ITessage;

//Typermedia
//todo:review: should the version without a type parameter remain? Could ITypermediaTessage<object> replace what it does today?
///<summary>A tuery or tommand whose caller waits until its handler has completed, instead of only sending it.<br/>
/// Implement one of the interfaces that extend it.</summary>
public interface ITypermediaTessage : ICannotBeSentRemotelyFromWithinTransaction, IExactlyOneReceiverTessage;
///<summary>A tessage whose handler returns a <typeparamref name="TResult"/> to the caller. The handler must not<br/>
/// return null.</summary>
public interface ITypermediaTessage<out TResult> : ITypermediaTessage where TResult : class
{
   internal Type ResultType => typeof(TResult);
}
///<summary>A tommand whose handler returns a <typeparamref name="TResult"/> to the caller.</summary>
public interface ITommand<out TResult> : ITommand, ITypermediaTessage<TResult> where TResult : class;

//todo:review: should the version without a type parameter remain? Could ITuery<object> replace what it does today?
///<summary>A tessage that asks its one handler for a result. The handler must only read. Implement<br/>
/// <see cref="ITuery{TResult}"/>, which declares the type of the result.</summary>
public interface ITuery : ITypermediaTessage;
///<summary>A tuery whose handler returns a <typeparamref name="TResult"/> to the caller. Implement<br/>
/// <see cref="IRemotableTuery{TResult}"/> or <see cref="IStrictlyLocalTuery{TTuery,TResult}"/>, which declare<br/>
/// where it is executed.</summary>
public interface ITuery<out TResult> : ITuery, ITypermediaTessage<TResult> where TResult : class;

///<summary>A tuery that creates its own result, from the data it contains. It needs no handler, and is not sent to<br/>
/// another endpoint.</summary>
public interface IResultCreatingTuery<out TResult> : ITuery<TResult> where TResult : class
{
   ///<summary>Creates the result. Must not return null.</summary>
   TResult CreateResult();
}

//Note that when you look at a strictly local tessage you have guarantees about its behavior that you don't have looking at just tessage with the absence of an explicit IRemotable declaration.
//The concrete types implementing the interfaces might have been remotable, making for lost guarantees.
//With the strictly local message types we can implement behavioral guarantees in frameworks, forbidding nonsensical combinations.
///<summary>A tessage that is executed only in the process of its caller, by a handler in the same container. It<br/>
/// needs no type mapping, and does not have to be serializable.</summary>
///<remarks>A type cannot be both an <see cref="IStrictlyLocalTessage"/> and an <see cref="IRemotableTessage"/>.<br/>
/// Using such a type throws.</remarks>
public interface IStrictlyLocalTessage;


//todo:review: Should the commented out type below exist?
//public interface IStrictlyLocalTevent : ITevent, IStrictlyLocalTessage;
//todo:review: should this inherit IMustBeSentTransactionally?
///<summary>A tommand that is executed in the process of its caller, in a unit of work. Execute it with<br/>
/// <c>ILocalTypermediaNavigatorSession</c> in the caller's unit of work, or with<br/>
/// <c>IIndependentLocalTypermediaNavigator</c> in one of its own.</summary>
public interface IStrictlyLocalTommand : ITommand, IMustBeSentTransactionally, IStrictlyLocalTessage;
///<summary>An <see cref="IStrictlyLocalTommand"/> whose handler returns a <typeparamref name="TResult"/> to the<br/>
/// caller.</summary>
public interface IStrictlyLocalTommand<out TResult> : ITommand<TResult>, IStrictlyLocalTommand where TResult : class;
///<summary>A tuery that is executed in the process of its caller. Execute it with<br/>
/// <c>ILocalTypermediaNavigatorSession</c> in the caller's scope, or with<br/>
/// <c>IIndependentLocalTypermediaNavigator</c> in one of its own. <typeparamref name="TTuery"/> is the type of the<br/>
/// tuery itself.</summary>
public interface IStrictlyLocalTuery<TTuery, out TResult> : ITuery<TResult>, IStrictlyLocalTessage where TTuery : IStrictlyLocalTuery<TTuery, TResult> where TResult : class;
///<summary>A tessage that can be sent to other endpoints. It must be serializable, and its type needs a type<br/>
/// mapping, which each endpoint that uses it must register.</summary>
public interface IRemotableTessage : ITessage;
///<summary>A tevent that is also delivered to other endpoints that subscribe to it, if the publisher's unit of<br/>
/// work commits. Unless it is an <see cref="IExactlyOnceTevent"/>, it is delivered best-effort: it is not stored,<br/>
/// deduplicated or retried, and can be lost.</summary>
public interface IRemotableTevent : ITevent, IRemotableTessage;
///<summary>A tommand that can be sent to other endpoints. Implement one of the interfaces that extend it, which<br/>
/// declare how it is delivered and handled: <see cref="IExactlyOnceTommand"/>, <see cref="IAtLeastOnceTommand"/>,<br/>
/// <see cref="IAtMostOnceTypermediaTommand"/> or <see cref="INonTransactionalTypermediaTommand"/>. A tommand that<br/>
/// is none of them cannot be sent.</summary>
public interface IRemotableTommand : ITommand, IRemotableTessage;
///<summary>An <see cref="IRemotableTommand"/> whose handler returns a <typeparamref name="TResult"/> to the<br/>
/// caller. Implement <see cref="IAtMostOnceTypermediaTommand{TResult}"/> or<br/>
/// <see cref="INonTransactionalTypermediaTommand{TResult}"/>.</summary>
public interface IRemotableTommand<out TResult> : ITommand<TResult>, IRemotableTommand where TResult : class;
///<summary>A tuery that can be sent to other endpoints. It is executed by the endpoint that handles its type.</summary>
///<remarks>Its handler must only read, since it can run twice for one call: if the connection is lost before the<br/>
/// result arrives, the tuery is sent once more.</remarks>
public interface IRemotableTuery<out TResult> : ITuery<TResult>, IRemotableTessage where TResult : class;

//Clients that are not .NET types need to send the query to the closest .NET endpoint before that will bounce the result back.
///<summary>An <see cref="IRemotableTuery{TResult}"/> that creates its own result, so it is not sent to an endpoint<br/>
/// and needs no handler. See <see cref="IResultCreatingTuery{TResult}"/>.</summary>
public interface IRemotableResultCreatingTuery<out TResult> : IRemotableTuery<TResult>, IResultCreatingTuery<TResult> where TResult : class;

///<summary>A tessage with an id, which stays the same wherever the tessage is sent or stored.</summary>
public interface ITessageWithIdentity : ITessage
{
   ///<summary>Identifies the tessage. Set it when the tessage is created, and never change it: endpoints use it to<br/>
   /// recognize a tessage that is delivered more than once.</summary>
   TessageId Id { get; }
}

///<summary>A tessage that is delivered until it arrives, and whose handling is retried if it fails, for as long as<br/>
/// the receiving endpoint's retry policy allows: 5 minutes by default. The endpoint then marks the tessage failed,<br/>
/// and does not handle it again until it is retried through the endpoint's administration.</summary>
public interface IAtLeastOnceTessage : ITessageWithIdentity, IRemotableTessage;

///<summary>A tessage whose handler's transactional effects commit at most once each time it is sent.</summary>
///<remarks>A handler that throws may be run again in a new transaction, so what it does outside the transaction<br/>
/// can happen more than once.</remarks>
public interface IAtMostOnceTessage : ITessageWithIdentity, IRemotableTessage, IMustBeHandledTransactionally;

///<summary>A tommand that is posted through a typermedia navigator, and executed by the endpoint that handles its<br/>
/// type. The caller waits for the handler, and gets its result or its failure.</summary>
///<remarks>Implement either <see cref="IAtMostOnceTypermediaTommand"/>, whose handler runs in a unit of work, or<br/>
/// <see cref="INonTransactionalTypermediaTommand"/>, whose handler runs outside any transaction. A handler cannot<br/>
/// be registered for a type that is neither.</remarks>
public interface IRemotableTypermediaTommand : IRemotableTommand, ITypermediaTessage;

///<summary>An <see cref="IRemotableTypermediaTommand"/> whose handler returns a <typeparamref name="TResult"/> to<br/>
/// the caller.</summary>
public interface IRemotableTypermediaTommand<out TResult> : IRemotableTypermediaTommand, IRemotableTommand<TResult> where TResult : class;

//todo:review: should the version without a type parameter remain?
///<summary>A typermedia tommand whose handler runs in a unit of work of its own. The handler's transactional<br/>
/// effects commit at most once each time the tommand is posted.</summary>
///<remarks>
/// <para>If the handler throws, the unit of work rolls back, and the caller gets the failure. The handler is run<br/>
/// again only if the database chose its unit of work as the victim of a deadlock.</para>
/// <para>Posting the same tommand twice executes it twice: typermedia tommands are not deduplicated by their<br/>
/// <see cref="ITessageWithIdentity.Id"/>.</para>
///</remarks>
public interface IAtMostOnceTypermediaTommand : IAtMostOnceTessage, IRemotableTypermediaTommand;
///<summary>An <see cref="IAtMostOnceTypermediaTommand"/> whose handler returns a <typeparamref name="TResult"/> to<br/>
/// the caller.</summary>
public interface IAtMostOnceTypermediaTommand<out TResult> : IAtMostOnceTypermediaTommand, IRemotableTypermediaTommand<TResult> where TResult : class;

///<summary>A typermedia tommand whose handler runs outside any transaction. Use it for work outside the database,<br/>
/// such as sending an email or running a program.</summary>
///<remarks>The handler runs at most once for each post. If it throws, what it did before that remains. Its only<br/>
/// time limit is the deadline of the call, at which its cancellation token is cancelled.</remarks>
public interface INonTransactionalTypermediaTommand : IRemotableTypermediaTommand;

///<summary>An <see cref="INonTransactionalTypermediaTommand"/> whose handler returns a<br/>
/// <typeparamref name="TResult"/> to the caller.</summary>
public interface INonTransactionalTypermediaTommand<out TResult> : INonTransactionalTypermediaTommand, IRemotableTypermediaTommand<TResult> where TResult : class;

///<summary>A tuery or typermedia tommand that is executed only by the endpoint it is addressed to. Use it for an<br/>
/// API that several endpoints serve, such as each running instance of an application.</summary>
///<remarks>The API that creates the tessage sets the endpoint, so code that navigates the API does not need to<br/>
/// know which endpoint executes it.</remarks>
public interface IEndpointAddressedTypermediaTessage : ITypermediaTessage, IRemotableTessage
{
   ///<summary>The only endpoint that executes the tessage. Set it when the tessage is created, and never change<br/>
   /// it.</summary>
   EndpointId Endpoint { get; }
}

///<summary>An <see cref="IRemotableTuery{TResult}"/> that is addressed to one endpoint. See<br/>
/// <see cref="IEndpointAddressedTypermediaTessage"/>.</summary>
public interface IEndpointAddressedTuery<out TResult> : IEndpointAddressedTypermediaTessage, IRemotableTuery<TResult> where TResult : class;

///<summary>An <see cref="IRemotableTypermediaTommand"/> that is addressed to one endpoint. See<br/>
/// <see cref="IEndpointAddressedTypermediaTessage"/>.</summary>
///<remarks>A type that implements it must also implement <see cref="IAtMostOnceTypermediaTommand"/> or<br/>
/// <see cref="INonTransactionalTypermediaTommand"/>.</remarks>
public interface IEndpointAddressedTypermediaTommand : IEndpointAddressedTypermediaTessage, IRemotableTypermediaTommand;

///<summary>An <see cref="IEndpointAddressedTypermediaTommand"/> whose handler returns a<br/>
/// <typeparamref name="TResult"/> to the caller.</summary>
public interface IEndpointAddressedTypermediaTommand<out TResult> : IEndpointAddressedTypermediaTommand, IRemotableTypermediaTommand<TResult> where TResult : class;

///<summary>A tessage whose handler's transactional effects commit exactly once, in the order in which the tessages<br/>
/// were sent, for as long as the receiving endpoint's retry policy allows. A tessage that the endpoint marks<br/>
/// failed is no longer part of the order.</summary>
///<remarks>The receiving endpoint can declare that a handler's tessages are unordered, or that only the order<br/>
/// within each partition is preserved. A handler that throws is run again in a new transaction, so what it does<br/>
/// outside the transaction can happen more than once.</remarks>
public interface IExactlyOnceTessage : IMustBeSentAndHandledTransactionally, IAtMostOnceTessage, IAtLeastOnceTessage;

///<summary>A tevent that is delivered exactly once to each endpoint that the publisher knows subscribes to it,<br/>
/// even if either endpoint restarts. It is stored in the publisher's transaction. See<br/>
/// <see cref="IExactlyOnceTessage"/>.</summary>
///<remarks>An endpoint that the publisher has not discovered yet does not get it, unless the publisher requires that<br/>
/// endpoint. A best-effort endpoint can neither publish it nor receive it from other endpoints.</remarks>
public interface IExactlyOnceTevent : IRemotableTevent, IExactlyOnceTessage;
///<summary>A tommand that is stored, and delivered to its one receiver, even across restarts. Its handler can run<br/>
/// again if a handling attempt fails or is interrupted. The tessages that its handler returns are published and<br/>
/// sent once.</summary>
public interface IAtLeastOnceTommand : IRemotableTommand, IAtLeastOnceTessage, IMustBeSentTransactionally;

///<summary>A tommand whose handler's transactional effects commit exactly once. If its handler runs later, in<br/>
/// another endpoint or as a deferred handler, the tommand is stored in the sender's transaction, and delivered<br/>
/// even if either endpoint restarts. Otherwise the handler runs in the sender's transaction. See<br/>
/// <see cref="IExactlyOnceTessage"/>. Send it with <see cref="TessageBus.IUnitOfWorkTommandSender"/> or<br/>
/// <see cref="TessageBus.IIndependentTommandSender"/>.</summary>
public interface IExactlyOnceTommand : IAtLeastOnceTommand, IExactlyOnceTessage;

///<summary>A tevent that wraps another tevent, and identifies the wrapped tevent's publisher by its own type.<br/>
/// Subscribe to a wrapper type to receive only the tevents of particular publishers, when several publishers<br/>
/// publish the same type of tevent.</summary>
///<remarks>Declare a wrapper interface for each publisher, with a covariant type parameter. In this example, a<br/>
/// subscriber to <c>IMammalTevent&lt;IBorn&gt;</c> receives the births of zebras and tigers, but not of other<br/>
/// animals. Compze.Teventive's base classes wrap the tevents of taggregates in this way by themselves.</remarks>
///<example><code>
/// <![CDATA[
/// interface IAnimalTevent<out TTevent> : IPublisherTevent<TTevent> where TTevent : ITevent;
/// interface IMammalTevent<out TTevent> : IAnimalTevent<TTevent> where TTevent : ITevent;
/// interface IZebraTevent<out TTevent> : IMammalTevent<TTevent> where TTevent : ITevent;
/// interface ITigerTevent<out TTevent> : IMammalTevent<TTevent> where TTevent : ITevent;
/// ]]>
/// </code></example>
public interface IPublisherTevent<out TTevent> : ITevent
   where TTevent : ITevent
{
   ///<summary>The wrapped tevent.</summary>
   TTevent Tevent { get; }
}
