using Compze.Internals.SystemBX.ReflectionBX;

namespace Compze.Tessaging.Administration;

///<summary>The exception that a handling attempt failed with, as text.</summary>
public sealed class HandlingFailure
{
   internal static HandlingFailure FromException(Exception exception) => new(exception.GetType().GetFullNameCompilable(), exception.Message, exception.StackTrace ?? string.Empty);

   internal HandlingFailure(string exceptionType, string message, string stackTrace)
   {
      ExceptionType = exceptionType;
      Message = message;
      StackTrace = stackTrace;
   }

   ///<summary>The full name of the exception's type.</summary>
   public string ExceptionType { get; }

   ///<summary>The message of the exception.</summary>
   public string Message { get; }
   ///<summary>The stack trace of the exception. Empty if it has none.</summary>
   public string StackTrace { get; }

   public override string ToString() => $"{ExceptionType}: {Message}{Environment.NewLine}{StackTrace}";
}
