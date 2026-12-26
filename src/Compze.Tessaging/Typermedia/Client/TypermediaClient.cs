using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia.Client._private;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.Typermedia.Client;

///<summary>Calls the typermedia APIs of endpoints from a program that has no endpoint itself, such as a user<br/>
/// interface or a command-line tool.</summary>
public class TypermediaClient : IAsyncDisposable
{
   readonly IDependencyInjectionContainer _container;
#pragma warning disable CA2213 // The container created the router, and disposes it.
   readonly TypermediaClientRouter _router;
#pragma warning restore CA2213

   ///<summary>Calls the endpoints that the client's registry lists.</summary>
   public IRemotableTypermediaNavigator Navigator { get; }

   internal TypermediaClient(IDependencyInjectionContainer container)
   {
      _container = container;
      _router = container.RootResolver.Resolve<TypermediaClientRouter>();
      Navigator = container.RootResolver.Resolve<IRemotableTypermediaNavigator>();
      _router.Start();
   }

   ///<summary>Builds a client. The client discovers endpoints in the background, and a call waits until the<br/>
   /// endpoint that it goes to has been discovered.</summary>
   ///<param name="containerBuilder">Builds the client's own container.</param>
   ///<param name="registry">Lists the endpoints to call, such as the registry that they announce themselves in, or<br/>
   /// one from <see cref="IEndpointRegistry.FromAddresses"/>. Do not dispose it before the client. The client does<br/>
   /// not dispose it.</param>
   ///<param name="build">Configures the client, including its transport.</param>
   public static TypermediaClient Build(IContainerBuilder containerBuilder, IEndpointRegistry registry, Action<TypermediaClientBuilder> build)
   {
      var builder = new TypermediaClientBuilder(containerBuilder, registry);
      build(builder);
      return builder.Build();
   }

   ///<summary>Disposes the client, without waiting for its calls. A call that waits for an endpoint throws a<br/>
   /// <see cref="TessageNotExecutedException"/>, and one that is being executed throws a<br/>
   /// <see cref="TessageOutcomeUnknownException"/>.</summary>
   public async ValueTask DisposeAsync()
   {
      await _router.DisposeAsync().caf(); //First, since it uses the transport, which the container disposes.
      await _container.DisposeAsync().caf();
   }
}
