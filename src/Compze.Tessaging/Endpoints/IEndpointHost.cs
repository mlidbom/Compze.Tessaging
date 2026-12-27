using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.Endpoints;

///<summary>Builds, starts and disposes several endpoints together, in one process. Create one with<br/>
/// <c>EndpointHost.Production.Create</c>, in Compze.Hosting, or with <c>TestingEndpointHost.Create</c>, in<br/>
/// Compze.Tessaging.Hosting.Testing.</summary>
///<remarks>A host is optional: an <see cref="IEndpoint"/> can also be built and started by itself. Disposing the<br/>
/// host disposes every endpoint, and throws what they throw. See <see cref="IEndpoint"/>. If the stop of an<br/>
/// endpoint times out, disposal throws the <see cref="TimeoutException"/>, and the host releases its resources<br/>
/// when all its endpoints have released theirs. Dispose it again to wait for that.</remarks>
public interface IEndpointHost : IAsyncDisposable
{
    ///<summary>Builds an endpoint from <paramref name="declaration"/> in the host's own environment, and adds it<br/>
    /// to the host.</summary>
    ExactlyOnceEndpoint RegisterEndpoint(IExactlyOnceEndpointDeclaration declaration);

    ///<summary>Builds an endpoint from <paramref name="declaration"/> in the host's own environment, and adds it<br/>
    /// to the host.</summary>
    BestEffortEndpoint RegisterEndpoint(IBestEffortEndpointDeclaration declaration);

    ///<summary>Builds an endpoint from <paramref name="declaration"/> in <paramref name="environment"/> instead of<br/>
    /// the host's own, and adds it to the host.</summary>
    ExactlyOnceEndpoint RegisterEndpoint(IExactlyOnceEndpointDeclaration declaration, IEndpointEnvironment environment);

    ///<summary>Builds an endpoint from <paramref name="declaration"/> in <paramref name="environment"/> instead of<br/>
    /// the host's own, and adds it to the host.</summary>
    BestEffortEndpoint RegisterEndpoint(IBestEffortEndpointDeclaration declaration, IEndpointEnvironment environment);

    ///<summary>The registered endpoints, in the order they were registered.</summary>
    IReadOnlyList<IEndpoint> Endpoints { get; }

    ///<summary>Starts all registered endpoints. Completes when all have started.</summary>
    ///<remarks>If an endpoint fails to start, or the start is cancelled, the host stops the endpoints that have<br/>
    /// started before this method throws. None is left running.</remarks>
    ///<param name="cancellationToken">Cancels the start, and stops every endpoint, also those that have already<br/>
    /// started.</param>
    ///<exception cref="AggregateException">One or more endpoints failed. It contains the failures to start,<br/>
    /// followed by any failures to stop. The message names each endpoint that failed.</exception>
    ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before all<br/>
    /// endpoints had started, and no endpoint failed.</exception>
    ///<exception cref="InvalidOperationException">The method was called inside a transaction, or the host is<br/>
    /// already started. The call changed nothing.</exception>
    Task StartAsync(CancellationToken cancellationToken = default);

    ///<summary>Completes when all the endpoints have stopped. Faults with the failures that<br/>
    /// <see cref="IEndpoint.Stopped"/> reported.</summary>
    ///<remarks>If an endpoint stops on a failure, the host stops its other endpoints. If that endpoint has a fatal<br/>
    /// failure and still has work running, this task faults at once, and the other endpoints may still be<br/>
    /// stopping. Otherwise it waits for all endpoints, and contains every failure. On a host that was never<br/>
    /// started, it completes when the host is disposed.</remarks>
    Task Stopped { get; }
}
