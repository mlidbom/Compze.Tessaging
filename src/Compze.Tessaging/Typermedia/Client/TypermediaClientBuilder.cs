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

///<summary>Builds a <see cref="TypermediaClient"/>. What <see cref="TypermediaClient.Build"/> passes to its build callback.</summary>
public sealed class TypermediaClientBuilder
{
   readonly IContainerBuilder _containerBuilder;
   readonly IEndpointRegistry _registry;
   Action<IComponentRegistrar>? _registerTransportProtocol;
   Action<IComponentRegistrar>? _declareRequiredTypeMappings;
   HandlerAvailabilityTimeout? _handlerAvailabilityTimeout;
   bool _composed;

   internal TypermediaClientBuilder(IContainerBuilder containerBuilder, IEndpointRegistry registry)
   {
      _containerBuilder = containerBuilder;
      _registry = registry;
   }

   ///<summary>Registers the client's components with its container.</summary>
   internal IComponentRegistrar Registrar => _containerBuilder.Registrar;

   //todo: This just taking an IComponentRegistrar feels iffy. Can we make setting up the transport easier and safer to do?
   ///<summary>Declares the transport over which the client calls endpoints: the one that they listen on. Only its client side, since a client runs no server.</summary>
   public TypermediaClientBuilder ConfigureTransport(Action<IComponentRegistrar> configure)
   {
      AssertCompositionOpen();
      State.Assert(_registerTransportProtocol is null, () => "The client already declared its transport protocol — a client speaks exactly one.");
      _registerTransportProtocol = configure;
      return this;
   }

   ///<summary>Declares the type mappings that the client requires: those of every assembly that has types that it sends or receives, with<br/>
   /// <c>registrar.RequireMappedTypesFromAssemblyContaining&lt;T&gt;()</c>.</summary>
   public TypermediaClientBuilder DeclareRequiredTypeMappings(Action<IComponentRegistrar> declare)
   {
      AssertCompositionOpen();
      State.Assert(_declareRequiredTypeMappings is null, () => "The client already declared its required type mappings.");
      _declareRequiredTypeMappings = declare;
      return this;
   }

   ///<summary>Declares how long a call waits at most for the endpoint that it goes to: until that endpoint is found, until its next process replaces one that stops,<br/>
   /// and until only one endpoint handles the type, if two do. A call that has waited that long throws a <see cref="HandlerUnavailableException"/>, a<br/>
   /// <see cref="NoHandlerForTypermediaTypeException"/> if the client has discovered no endpoint that handles the type, or a <see cref="MultipleHandlersForTypermediaTypeException"/>. Declared at most once. The default is 30 seconds, as for an endpoint.</summary>
   ///<remarks>The time begins to count once the client has tried to connect to every endpoint that its registry lists as the client is built. So with<br/>
   /// <see cref="TimeSpan.Zero"/>, a call goes to an endpoint that is there, and otherwise fails at once.</remarks>
   ///<remarks>It doesn't limit how long an endpoint takes to execute the call: the call's <see cref="RemoteCallDeadline"/> does.</remarks>
   public TypermediaClientBuilder SetHandlerAvailabilityTimeout(TimeSpan timeout)
   {
      AssertCompositionOpen();
      State.Assert(_handlerAvailabilityTimeout is null, () => "The client already declared its handler-availability timeout: a client has exactly one.");
      _handlerAvailabilityTimeout = new HandlerAvailabilityTimeout(timeout);
      return this;
   }

   void AssertCompositionOpen() =>
      State.Assert(!_composed, () => "The client is already composed — the builder exists only inside the build callback.");

   internal TypermediaClient Build()
   {
      State.Assert(_registerTransportProtocol is not null,
                   () => "The client declares no transport protocol. Declare the transport-client strategy in the composition — e.g. client.ConfigureTransport(registrar => registrar.NamedPipeEndpointTransportClient()).");

      Registrar.Register(Singleton.For<ConnectionLog>().Instance(ConnectionLog.OfClient));
      _registerTransportProtocol!(Registrar);
      TypermediaSerializer.RegisterWith(Registrar);
      _declareRequiredTypeMappings?.Invoke(Registrar);

      var timeout = _handlerAvailabilityTimeout ?? HandlerAvailabilityTimeout.Default;
      Registrar.TypermediaTransport()
               .Register(Singleton.For<TypermediaClientRouter>()
                                  .CreatedBy((ITypeMap typeMap, IEndpointInformationQueryTransport transport, TimeProvider clock) => new TypermediaClientRouter(_registry, typeMap, transport, clock)),
                         Singleton.For<ITypermediaRouting>()
                                  .CreatedBy((TypermediaClientRouter router, ITypermediaTransport transport, TimeProvider clock, ConnectionLog log) =>
                                                new RemoteTypermediaRouting(new TypermediaRouteWaits(router, timeout, clock, HandlerWaitEndReason.ClientDisposal).Create, transport, log)))
               .RemotableTypermediaNavigator();

      _composed = true;
      return new TypermediaClient(_containerBuilder.Build());
   }
}
