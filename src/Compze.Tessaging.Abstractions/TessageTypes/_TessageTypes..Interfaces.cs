

// ReSharper disable MemberCanBeInternal

using Compze.Tessaging.Endpoints;

#pragma warning disable CA1040 //We define a number of empty marker interfaces here that are vital for framework functionality
// ReSharper disable UnusedTypeParameter

namespace Compze.Tessaging.TessageTypes;

///<summary>A message that is routed to its handlers by its .NET type.</summary>
public interface ITessage;

///<summary>A tessage that reports that something has happened. It can have any number of handlers.</summary>
public interface ITevent : ITessage;

public interface IExactlyOneReceiverTessage : ITessage;

///<summary>A tessage that tells its one handler to do something.</summary>
///<remarks>Sending or executing a tommand that is not valid according to its<br/>
/// <see cref="System.ComponentModel.DataAnnotations"/> attributes throws.</remarks>
public interface ITommand : IExactlyOneReceiverTessage;

//todo:review: Should the commented out type below exist?
//public interface IFireAndForgetTommand : ITommand;

//Transactional behavior marker interfaces
public interface IMustBeSentTransactionally : ITessage;
public interface IMustBeHandledTransactionally : ITessage;
public interface IMustBeSentAndHandledTransactionally : IMustBeSentTransactionally, IMustBeHandledTransactionally;
public interface ICannotBeSentRemotelyFromWithinTransaction : ITessage;

//Typermedia
//todo:review: should the version without a type parameter remain? Could ITypermediaTessage<object> replace what it does today?
public interface ITypermediaTessage : ICannotBeSentRemotelyFromWithinTransaction, IExactlyOneReceiverTessage;
///<summary>A tessage whose handler returns a <typeparamref name="TResult"/> to the caller. The handler must not<br/>
/// return null.</summary>
public interface ITypermediaTessage<out TResult> : ITypermediaTessage where TResult : class
{
   internal Type ResultType => typeof(TResult);
}
public interface ITommand<out TResult> : ITommand, ITypermediaTessage<TResult> where TResult : class;

//todo:review: should the version without a type parameter remain? Could ITuery<object> replace what it does today?
public interface ITuery : ITypermediaTessage;
public interface ITuery<out TResult> : ITuery, ITypermediaTessage<TResult> where TResult : class;

///<summary>A tuery that creates its own result, from the data it contains. It needs no handler, and is not sent to<br/>
/// another endpoint.</summary>
public interface IResultCreatingTuery<out TResult> : ITuery<TResult> where TResult : class
{
   TResult CreateResult();
}

//Note that when you look at a strictly local tessage you have guarantees about its behavior that you don't have looking at just tessage with the absence of an explicit IRemotable declaration.
//The concrete types implementing the interfaces might have been remotable, making for lost guarantees.
//With the strictly local message types we can implement behavioral guarantees in frameworks, forbidding nonsensical combinations.
public interface IStrictlyLocalTessage;


//todo:review: Should the commented out type below exist?
//public interface IStrictlyLocalTevent : ITevent, IStrictlyLocalTessage;
//todo:review: should this inherit IMustBeSentTransactionally?
public interface IStrictlyLocalTommand : ITommand, IMustBeSentTransactionally, IStrictlyLocalTessage;
public interface IStrictlyLocalTommand<out TResult> : ITommand<TResult>, IStrictlyLocalTommand where TResult : class;
public interface IStrictlyLocalTuery<TTuery, out TResult> : ITuery<TResult>, IStrictlyLocalTessage where TTuery : IStrictlyLocalTuery<TTuery, TResult> where TResult : class;
public interface IRemotableTessage : ITessage;
public interface IRemotableTevent : ITevent, IRemotableTessage;
public interface IRemotableTommand : ITommand, IRemotableTessage;
public interface IRemotableTommand<out TResult> : ITommand<TResult>, IRemotableTommand where TResult : class;
///<summary>A tuery that can be sent to other endpoints. It is executed by the endpoint that handles its type.</summary>
///<remarks>Its handler must only read, since it can run twice for one call: if the connection is lost before the<br/>
/// result arrives, the tuery is sent once more.</remarks>
public interface IRemotableTuery<out TResult> : ITuery<TResult>, IRemotableTessage where TResult : class;

//Clients that are not .NET types need to send the query to the closest .NET endpoint before that will bounce the result back.
public interface IRemotableResultCreatingTuery<out TResult> : IRemotableTuery<TResult>, IResultCreatingTuery<TResult> where TResult : class;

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
public interface IAtMostOnceTypermediaTommand : IAtMostOnceTessage, IRemotableTypermediaTommand;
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

public interface IExactlyOnceTevent : IRemotableTevent, IExactlyOnceTessage;
///<summary>A tommand that is stored, and delivered to its one receiver, even across restarts. Its handler can run<br/>
/// again if a handling attempt fails or is interrupted. The tessages that its handler returns are published and<br/>
/// sent once.</summary>
public interface IAtLeastOnceTommand : IRemotableTommand, IAtLeastOnceTessage, IMustBeSentTransactionally;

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
   TTevent Tevent { get; }
}
