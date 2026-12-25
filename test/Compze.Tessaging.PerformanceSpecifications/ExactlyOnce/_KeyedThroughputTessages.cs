using Compze.Tessaging;
using Compze.Tessaging.TessageTypes;

// ReSharper disable MemberCanBeInternal serialization...

namespace Compze.Tessaging.PerformanceSpecifications.ExactlyOnce;

public interface IKeyedThroughputTevent : IExactlyOnceTevent
{
   Guid Key { get; }

   int NumberWithinItsKey { get; }

   int HandlerWorkMilliseconds { get; }

   interface Published : IKeyedThroughputTevent;
}

public class KeyedThroughputTevent : IKeyedThroughputTevent.Published
{
   public KeyedThroughputTevent(Guid key, int numberWithinItsKey, int handlerWorkMilliseconds)
   {
      Key = key;
      NumberWithinItsKey = numberWithinItsKey;
      HandlerWorkMilliseconds = handlerWorkMilliseconds;
   }

   public TessageId Id { get; private set; } = TessageId.New();
   public Guid Key { get; set; }
   public int NumberWithinItsKey { get; set; }
   public int HandlerWorkMilliseconds { get; set; }
}
