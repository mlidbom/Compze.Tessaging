
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus;

public static class PublisherTeventMI
{
   extension<TTevent>(IEnumerable<IPublisherTevent<TTevent>> @this) where TTevent : ITevent
   {
      ///<summary>Returns the wrapped tevent of each wrapper.</summary>
      public IEnumerable<TTevent> SelectTevents() => @this.Select(it => it.Tevent);
   }
}
