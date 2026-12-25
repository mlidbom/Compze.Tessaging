namespace Compze.Tessaging.Endpoints._private;

class FatalEndpointStartupException : Exception
{
   internal FatalEndpointStartupException(EndpointConfiguration endpoint, Exception fatalFailure)
      : base($"The start of endpoint '{endpoint.Name}' ({endpoint.Id}) was ended by a fatal failure of the endpoint's own machinery, which stopped the endpoint: the inner exception is what it stopped on, which its {nameof(IEndpoint.Stopped)} task faults with too. A stopped endpoint never starts again: build a new one from its declaration.",
             fatalFailure) {}
}
