using Compze.Tessaging.Engine._private;

namespace Compze.Tessaging.TessageBus._private;

sealed class DynamicTeventObservers : IDynamicTeventObservers
{
   readonly TeventObservationDispatcher _dispatcher;

   internal DynamicTeventObservers(TeventObservationDispatcher dispatcher) => _dispatcher = dispatcher;

   public IDynamicTeventObservation ObserveTevents(Action<ITeventObservationRegistrar> observe) => _dispatcher.ObserveTevents(observe);
}
