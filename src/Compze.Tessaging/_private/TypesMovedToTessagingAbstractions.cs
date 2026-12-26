using System.Runtime.CompilerServices;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Typermedia;

//These types moved from this assembly to Compze.Tessaging.Abstractions, so that a tapi can use them with that package alone. An
//assembly that was compiled against a version of Compze.Tessaging that contained them, such as a released package that uses this
//one, looks for them here. These attributes tell the runtime where they are now.
[assembly: TypeForwardedTo(typeof(EndpointId))]
[assembly: TypeForwardedTo(typeof(IEndpointIdentity))]
[assembly: TypeForwardedTo(typeof(NavigationSpecification))]
[assembly: TypeForwardedTo(typeof(NavigationSpecification<>))]
