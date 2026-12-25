namespace Compze.Tessaging.TessageBus._internal.AtLeastOnce;

enum Phase : short
{
   Started = 0,
   AwaitingPolicy = 1,
   Retry = 2
}
