using System.Runtime.CompilerServices;
using Compze.Internals.Logging;

namespace Compze.Tessaging._private.Transport;

///<summary>Logs what happens to the connections over which an endpoint or a <see cref="Typermedia.Client.TypermediaClient"/> calls others: that a process can't be<br/>
/// reached, rejects a call because it is stopping, or can be reached again.</summary>
///<remarks>The container of an endpoint or a client has its own, for the code that is the same in both, such as the transport client.</remarks>
abstract class ConnectionLog
{
   ///<summary>An endpoint's: for whoever operates it.</summary>
   internal static readonly ConnectionLog OfEndpoint = new EndpointLog();

   ///<summary>A client's: at debug level only. What concerns a call is in the exception that the call throws. The rest must not reach whoever runs the program, such as a<br/>
   /// command whose call succeeds while another registered process can't be reached: until the program chooses a backend, Compze logs to standard error.</summary>
   internal static readonly ConnectionLog OfClient = new ClientLog();

   ///<summary>Logs <paramref name="change"/>, which was to be expected, such as that an endpoint is stopping.</summary>
   internal abstract void Report(ILogger logger, string change, [CallerMemberName] string caller = "");

   ///<summary>Logs <paramref name="consequence"/>, the consequence of <paramref name="failure"/>.</summary>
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
