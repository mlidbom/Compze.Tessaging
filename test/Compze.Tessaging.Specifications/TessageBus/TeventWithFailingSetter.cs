using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Specifications.TessageBus;

public class TeventWithFailingSetter : IRemotableTevent
{
   internal const string Failure = "The subscriber could not restore the tevent property.";
   public int Number
   {
      get => 1;
      set => throw new InvalidOperationException(Failure);
   }
}
