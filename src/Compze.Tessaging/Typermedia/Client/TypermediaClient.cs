using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia.Client._private;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.Typermedia.Client;

///<summary>The pure client: for a program that calls endpoints' typermedia and is no endpoint itself, such as a user interface or a command. It serves nothing, and<br/>
/// no endpoint discovers it. Its <see cref="Navigator"/> is all it does.</summary>
///<remarks>It finds the endpoints that it calls through an <see cref="IEndpointRegistry"/>, as an endpoint does, and its navigator behaves as an endpoint's: a call waits<br/>
/// until the endpoint that it goes to is found, also while a new process replaces that endpoint's current one. For endpoints at addresses that the<br/>
/// program knows, use the registry <see cref="IEndpointRegistry.FromAddresses"/>.</remarks>
///<remarks>It has a container of its own, as an endpoint has. In it, the program declares the transport that the endpoints use, and the type mappings that it shares with<br/>
/// them.</remarks>
public class TypermediaClient : IAsyncDisposable
{
   readonly IDependencyInjectionContainer _container;
#pragma warning disable CA2213 // The container created the router, and disposes it.
   readonly TypermediaClientRouter _router;
#pragma warning restore CA2213

   ///<summary>Calls the typermedia of the endpoints that the client's registry lists.</summary>
   public IRemotableTypermediaNavigator Navigator { get; }

   internal TypermediaClient(IDependencyInjectionContainer container)
   {
      _container = container;
      _router = container.RootResolver.Resolve<TypermediaClientRouter>();
      Navigator = container.RootResolver.Resolve<IRemotableTypermediaNavigator>();
      _router.Start();
   }

   ///<summary>Builds a client that finds endpoints through <paramref name="registry"/>, and returns at once: it finds them in the background, and a call waits for the<br/>
   /// endpoint that it goes to.</summary>
   ///<param name="containerBuilder">Builds the client's own container.</param>
   ///<param name="registry">Lists the endpoints that the client calls: such as the registry they announce themselves in, or<br/>
   /// <see cref="IEndpointRegistry.FromAddresses"/> for endpoints at known addresses. The client doesn't dispose it, and uses it until the client itself is disposed.</param>
   ///<param name="build">Declares the client's transport, and what else it needs.</param>
   public static TypermediaClient Build(IContainerBuilder containerBuilder, IEndpointRegistry registry, Action<TypermediaClientBuilder> build)
   {
      var builder = new TypermediaClientBuilder(containerBuilder, registry);
      build(builder);
      return builder.Build();
   }

   ///<summary>Disposes the client. A call that waits for an endpoint to be found fails at once with a <see cref="TessageNotExecutedException"/>, and one that an endpoint<br/>
   /// is executing with a <see cref="TessageOutcomeUnknownException"/>.</summary>
   public async ValueTask DisposeAsync()
   {
      await _router.DisposeAsync().caf(); //First, since it uses the transport, which the container disposes.
      await _container.DisposeAsync().caf();
   }
}
