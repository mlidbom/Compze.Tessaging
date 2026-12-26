namespace Compze.Tessaging.Endpoints._private;

class FatalEndpointStartupException : Exception
{
   internal FatalEndpointStartupException(EndpointConfiguration endpoint, Exception fatalFailure)
      : base($"The start of endpoint '{endpoint.Name}' ({endpoint.Id}) failed because of an internal fatal failure, which stopped the endpoint. The inner exception is that failure. The endpoint's {nameof(IEndpoint.Stopped)} task faults with it too. A stopped endpoint cannot be started again. Build a new endpoint from its declaration.",
             fatalFailure) {}
}
