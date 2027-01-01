using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

public abstract partial class EndpointHostTestBase
{
   ///<summary>The ids of the endpoints in one specification. They are the same in every host that the specification starts, and<br/>
   /// differ from those in every other specification.</summary>
   ///<remarks>Specifications run at the same time. If their endpoints had the same ids, a sender could take the Backend of<br/>
   /// another specification for the next process of its own Backend, when the operating system has given it the TCP port of<br/>
   /// the sender's stopped Backend.</remarks>
   protected sealed class SpecificationEndpointIds
   {
      internal SpecificationEndpointIds() {}

      public EndpointId Backend { get; } = EndpointId.New();
      public EndpointId Remote { get; } = EndpointId.New();
      public EndpointId RemoteSuccessor { get; } = EndpointId.New();

      [ThreadStatic] static SpecificationEndpointIds? _declaring;

      ///<summary>The ids for the declaration that <see cref="Declare{TDeclaration}"/> is creating. A declaration reads its id from a static<br/>
      /// property, <see cref="IEndpointIdentity.Id"/>, in its constructor.</summary>
      internal static SpecificationEndpointIds Declaring =>
         _declaring ?? throw new InvalidOperationException($"The id of this endpoint differs between specifications. Get it from {nameof(EndpointHostTestBase)}.{nameof(EndpointIds)}.");

      internal TDeclaration Declare<TDeclaration>(Func<TDeclaration> createDeclaration)
      {
         _declaring = this;
         try { return createDeclaration(); }
         finally { _declaring = null; }
      }
   }
}
