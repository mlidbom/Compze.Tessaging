using Compze.Tessaging.TessageTypes;

namespace Compze.Tests.AbstractionsOnlyTapi;

public class GreetingTuery : Remotable.NonTransactional.Tueries.Tuery<Greeting>
{
   public string Name { get; set; } = "";
}
