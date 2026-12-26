using Compze.Tessaging.Engine.HandlerRegistration;

namespace Compze.Tessaging.Engine.Exceptions;

///<summary>Thrown when a tommand or tuery is executed in its own process, and no handler is registered for its<br/>
/// type.</summary>
public class NoHandlerException(Type tessageType) : Exception($"No handler registered for tessage type: {tessageType.FullName}");
