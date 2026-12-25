using Compze.Tessaging.TessageTypes;

namespace Compze.Tests.AbstractionsOnlyTapi;

public interface IGreeterTevent : IRemotableTevent
{
   interface Greeted : IGreeterTevent
   {
      string Name { get; }
   }
}
