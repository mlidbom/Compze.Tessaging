using Compze.Tessaging.Engine;

namespace Compze.Tessaging.TessageBus;

///<summary>Registers handlers of tevents and exactly-once tommands. Can be used only until the callback it is<br/>
/// passed to returns.</summary>
///<remarks>The handlers of a tevent run in the order they were registered, across both tevent registrars.</remarks>
public interface ITessageBusHandlerRegistrar
{
   IExactlyOnceTommandHandlerRegistrar ExactlyOnceTommands { get; }
   IExactlyOnceTeventHandlerRegistrar ExactlyOnceTevents { get; }
   IBestEffortTeventHandlerRegistrar BestEffortTevents { get; }

   internal void AllowMissingDependencies();
}
