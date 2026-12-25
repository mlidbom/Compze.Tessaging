namespace Compze.Tessaging._private.SystemBX.ThreadingBX;

interface IBackgroundExceptionReporter
{
   void ReportException(Exception exception);

   IReadOnlyList<Exception> ReportedExceptions { get; }
}
