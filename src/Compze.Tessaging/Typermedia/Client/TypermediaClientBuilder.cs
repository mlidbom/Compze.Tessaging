using Compze.Tessaging.Typermedia.Client._private;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia._private;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.Typermedia.Client;

///<summary>Configures a <see cref="TypermediaClient"/> while it is being built. Passed to the callback of<br/>
/// <see cref="TypermediaClient.Build"/>.</summary>
public sealed class TypermediaClientBuilder
{
   readonly IContainerBuilder _containerBuilder;
   readonly IEndpointRegistry _registry;
   Action<IComponentRegistrar>? _registerTransportProtocol;
   Action<IComponentRegistrar>? _declareRequiredTypeMappings;
   HandlerAvailabilityTimeout? _handlerAvailabilityTimeout;
   bool _isComposed;

   internal TypermediaClientBuilder(IContainerBuilder containerBuilder, IEndpointRegistry registry)
   {
      _containerBuilder = containerBuilder;
      _registry = registry;
   }

   internal IComponentRegistrar Registrar => _containerBuilder.Registrar;

   //todo: This just taking an IComponentRegistrar feels iffy. Can we make setting up the transport easier and safer to do?
   ///<summary>Configures the transport of the endpoints that the client calls, with<br/>
   /// <c>registrar.NamedPipeEndpointTransportClient()</c> or <c>registrar.TcpEndpointTransportClient()</c>. Must<br/>
   /// be called exactly once.</summary>
   public TypermediaClientBuilder ConfigureTransport(Action<IComponentRegistrar> configure)
   {
      AssertCompositionOpen();
      State.Assert(_registerTransportProtocol is null, () => "The client already declared its transport protocol — a client speaks exactly one.");
      _registerTransportProtocol = configure;
      return this;
   }

   ///<summary>Registers the type mappings of the tueries and tommands that the client sends, with<br/>
   /// <c>registrar.RequireMappedTypesFromAssemblyContaining&lt;T&gt;()</c>. Can be called only once.</summary>
   public TypermediaClientBuilder DeclareRequiredTypeMappings(Action<IComponentRegistrar> declare)
   {
      AssertCompositionOpen();
      State.Assert(_declareRequiredTypeMappings is null, () => "The client already declared its required type mappings.");
      _declareRequiredTypeMappings = declare;
      return this;
   }

   ///<summary>Sets how long a call waits when the endpoint that handles its type cannot be reached, or several<br/>
   /// endpoints handle it, before it throws. The default is 30 seconds. Can be called only once.</summary>
   ///<remarks>
   /// <para>The time is counted from when the client has tried to connect to every endpoint that its registry<br/>
   /// listed when the client was built. So with <see cref="TimeSpan.Zero"/>, a call to an endpoint that was<br/>
   /// running then still succeeds.</para>
   /// <para>It does not limit how long the endpoint takes to execute the call. Use a<br/>
   /// <see cref="RemoteCallDeadline"/> for that.</para>
   ///</remarks>
   public TypermediaClientBuilder SetHandlerAvailabilityTimeout(TimeSpan timeout)
   {
      AssertCompositionOpen();
      State.Assert(_handlerAvailabilityTimeout is null, () => "The client already declared its handler-availability timeout: a client has exactly one.");
      _handlerAvailabilityTimeout = new HandlerAvailabilityTimeout(timeout);
      return this;
   }

   void AssertCompositionOpen() =>
      State.Assert(!_isComposed, () => "The client is already composed — the builder exists only inside the build callback.");

   internal TypermediaClient Build()
   {
      State.Assert(_registerTransportProtocol is not null,
                   () => "The client declares no transport protocol. Declare the transport-client strategy in the composition — e.g. client.ConfigureTransport(registrar => registrar.NamedPipeEndpointTransportClient()).");

      Registrar.Register(Singleton.For<ConnectionLog>().Instance(ConnectionLog.ForClient));
      _registerTransportProtocol!(Registrar);
      TypermediaSerializer.RegisterWith(Registrar);
      _declareRequiredTypeMappings?.Invoke(Registrar);

      var timeout = _handlerAvailabilityTimeout ?? HandlerAvailabilityTimeout.Default;
      Registrar.TypermediaTransport()
               .Register(Singleton.For<TypermediaClientRouter>()
                                  .CreatedBy((ITypeMap typeMap, IEndpointInformationQueryTransport transport, TimeProvider clock) => new TypermediaClientRouter(_registry, typeMap, transport, clock)),
                         Singleton.For<ITypermediaRouting>()
                                  .CreatedBy((TypermediaClientRouter router, ITypermediaTransport transport, TimeProvider clock, ConnectionLog log) =>
                                                new RemoteTypermediaRouting(new TypermediaRouteWaitFactory(router, timeout, clock, HandlerWaitEndReason.ClientDisposal).Create, transport, log)))
               .RemotableTypermediaNavigator();

      _isComposed = true;
      return new TypermediaClient(_containerBuilder.Build());
   }
}
