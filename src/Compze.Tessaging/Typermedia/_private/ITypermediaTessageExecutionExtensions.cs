using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia._private;

static class ITypermediaTessageExecutionExtensions
{
   extension(ITypermediaTessage @this)
   {
      internal void AssertAddressedTo(EndpointId endpoint)
      {
         if(@this is IEndpointAddressedTypermediaTessage addressedTessage)
            State.Assert(addressedTessage.Endpoint == endpoint, $"The {@this.GetType().FullName} is addressed to endpoint {addressedTessage.Endpoint}, and arrived at endpoint {endpoint}, which must not execute it.");
      }
   }
}
