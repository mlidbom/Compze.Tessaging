namespace Compze.Tessaging.Typermedia;

///<summary>Thrown when the handler of a remotable tuery or typermedia tommand threw, or returned a result that<br/>
/// could not be serialized. The message contains the original exception with its stack trace.</summary>
///<remarks>If the handler runs in a unit of work, that has rolled back. What the handler did outside its<br/>
/// transaction remains.</remarks>
public sealed class TessageHandlerFailedException : Exception
{
   internal TessageHandlerFailedException(string details, string originalExceptionType, string originalExceptionMessage) : base(details)
   {
      OriginalExceptionType = originalExceptionType;
      OriginalExceptionMessage = originalExceptionMessage;
   }

   ///<summary>The full name of the original exception's type. Use it only for display and logging.</summary>
   ///<remarks>Do not make decisions by it. If the caller must act on a situation, return that in the result of the<br/>
   /// tuery or tommand instead.</remarks>
   public string OriginalExceptionType { get; }

   ///<summary>The message of the original exception. Empty if it has none.</summary>
   public string OriginalExceptionMessage { get; }
}
