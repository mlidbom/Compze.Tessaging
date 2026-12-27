using Compze.Tessaging.TessageTypes;

// ReSharper disable PropertyCanBeMadeInitOnly.Global serialization...

namespace Compze.Tessaging.IntegrationSpecifications.MovedTommandHandlers;

public class MovedTommand : Remotable.ExactlyOnce.Tommand
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public MovedTommand() {}
   public MovedTommand(int number) => Number = number;

   public int Number { get; set; }
}

public interface ISenderTevent : IExactlyOnceTevent
{
   int Number { get; }

   interface Published : ISenderTevent;
}

public class SenderTevent : ISenderTevent.Published
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public SenderTevent() {}
   public SenderTevent(int number) => Number = number;

   public TessageId Id { get; private set; } = TessageId.New();
   public int Number { get; set; }
}

public class OriginalHandlerTuery : Remotable.NonTransactional.Tueries.Tuery<HandlerDescription>;

public class SuccessorTuery : Remotable.NonTransactional.Tueries.Tuery<HandlerDescription>;

public class HandlerDescription
{
   public string EndpointName { get; set; } = "";
}
