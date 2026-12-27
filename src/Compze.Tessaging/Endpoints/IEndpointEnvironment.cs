using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.Endpoints;

///<summary>What depends on where an endpoint is deployed: its transport, how it discovers other endpoints, and the<br/>
/// domain database of an exactly-once endpoint.</summary>
///<remarks>Implement it once for each deployment. Pass it to the <see cref="IEndpointHost"/>, which uses it for<br/>
/// all its endpoints, or to <see cref="IExactlyOnceEndpointDeclaration.Build"/>. If one endpoint needs something<br/>
/// more, register it with an implementation that delegates to the shared one and adds that.</remarks>
public interface IEndpointEnvironment
{
   ///<summary>Configures the transport and discovery of an endpoint that is being built.</summary>
   void Configure(EndpointBuilder endpointBuilder);

   //refactor: An environment that hosts only best-effort endpoints must implement this anyway, with a body that is never
   //   called. The exactly-once tier's part, in an interface of its own that only environments hosting exactly-once endpoints
   //   implement, would make the requirement visible in the types. (website-and-docs, 2026-11-24)
   ///<summary>Configures the domain database of an exactly-once endpoint, with<br/>
   /// <see cref="ExactlyOnceEndpointBuilder.ConfigurePersistence"/>. Not called for best-effort endpoints, which<br/>
   /// have no database.</summary>
   void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder);
}
