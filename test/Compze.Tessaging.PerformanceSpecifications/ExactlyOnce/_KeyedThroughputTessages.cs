using System.Text.Json.Serialization;
using Compze.Tessaging;
using Compze.Tessaging.TessageTypes;

// ReSharper disable MemberCanBeInternal serialization...

namespace Compze.Tessaging.PerformanceSpecifications.ExactlyOnce;

public interface IKeyedThroughputTevent : IExactlyOnceTevent
{
   Guid Key { get; }

   int NumberWithinKey { get; }

   int HandlerWorkMilliseconds { get; }

   interface Published : IKeyedThroughputTevent;
}

public class KeyedThroughputTevent : IKeyedThroughputTevent.Published
{
   public KeyedThroughputTevent(Guid key, int numberWithinKey, int handlerWorkMilliseconds)
   {
      Key = key;
      NumberWithinKey = numberWithinKey;
      HandlerWorkMilliseconds = handlerWorkMilliseconds;
   }

   public TessageId Id { get; private set; } = TessageId.New();
   public Guid Key { get; set; }
   [JsonPropertyName("NumberWithinItsKey")] public int NumberWithinKey { get; set; }
   public int HandlerWorkMilliseconds { get; set; }
}
