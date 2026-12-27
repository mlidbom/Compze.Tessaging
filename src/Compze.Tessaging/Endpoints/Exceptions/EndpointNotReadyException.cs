namespace Compze.Tessaging.Endpoints.Exceptions;

///<summary>Thrown by <see cref="IEndpoint.AwaitReadinessAsync"/> when its timeout expires before the endpoint can<br/>
/// reach a handler for every type. The message names each of those types, and the known endpoints that handle it.<br/>
/// If there is none, the endpoint that handles it is probably not deployed, or not configured correctly.</summary>
public class EndpointNotReadyException(string message) : Exception(message);
