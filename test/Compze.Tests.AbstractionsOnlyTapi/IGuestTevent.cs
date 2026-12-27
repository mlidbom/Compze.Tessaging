using Compze.Tessaging.TessageTypes;

namespace Compze.Tests.AbstractionsOnlyTapi;

public interface IGuestTevent : IExactlyOnceTevent
{
   interface Arrived : IGuestTevent
   {
      string Name { get; }
   }

   interface Left : IGuestTevent
   {
      string Name { get; }
   }
}
