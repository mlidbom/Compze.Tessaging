using System.Runtime.CompilerServices;
using Compze.Internals.Logging;

namespace Compze.Tessaging._private.Transport;

abstract class ConnectionLog
{
   internal static readonly ConnectionLog ForEndpoint = new EndpointLog();

   internal static readonly ConnectionLog ForClient = new ClientLog();

   internal abstract void Report(ILogger logger, string change, [CallerMemberName] string caller = "");

   internal abstract void ReportFailure(ILogger logger, Exception failure, string consequence, [CallerMemberName] string caller = "");

   sealed class EndpointLog : ConnectionLog
   {
      internal override void Report(ILogger logger, string change, string caller = "") => logger.Info(change, caller);
      internal override void ReportFailure(ILogger logger, Exception failure, string consequence, string caller = "") => logger.Warning(failure, consequence, caller);
   }

   sealed class ClientLog : ConnectionLog
   {
      internal override void Report(ILogger logger, string change, string caller = "") => logger.Debug(change, caller);

      internal override void ReportFailure(ILogger logger, Exception failure, string consequence, string caller = "")
      {
         if(logger.IsEnabled(LogLevel.Debug)) logger.Debug(string.Concat(consequence, " ", failure), caller);
      }
   }
}
