using Compze.Tessaging;
using Compze.Tessaging.TessageTypes;

// ReSharper disable MemberCanBeInternal Used by the serializer.

namespace Compze.Tessaging.PerformanceSpecifications.ExactlyOnce;

public class ThroughputTommand : Remotable.ExactlyOnce.Tommand;

public interface IThroughputTevent : IExactlyOnceTevent
{
   interface Published : IThroughputTevent;
}

public class ThroughputTevent : IThroughputTevent.Published
{
   public TessageId Id { get; private set; } = TessageId.New();
}
