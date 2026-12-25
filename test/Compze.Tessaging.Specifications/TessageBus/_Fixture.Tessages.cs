using System.Text.Json.Serialization;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Specifications.ExactlyOnce;

namespace Compze.Tessaging.Specifications.TessageBus;

public class CancellationWaitingTommand : Remotable.ExactlyOnce.Tommand;

#pragma warning disable CA1040 // Marker interfaces used for type-routing — a tevent's interface hierarchy IS its routing
public interface ICancellationTevent : ITevent
{
   interface WithCancellationWaitingHandler : ICancellationTevent;
}
#pragma warning restore CA1040

public class CancellationWaitingTevent : ICancellationTevent.WithCancellationWaitingHandler;

public class UnhandledTommand : Remotable.ExactlyOnce.Tommand;

public class InlineTommand : Remotable.ExactlyOnce.Tommand;

public class DeferredStep : Remotable.ExactlyOnce.Tommand
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public DeferredStep() {}
   public DeferredStep(int number, int subsequentStepCount = 0)
   {
      Number = number;
      SubsequentStepCount = subsequentStepCount;
   }

   // ReSharper disable PropertyCanBeMadeInitOnly.Global serialization...
   public int Number { get; set; }
   [JsonPropertyName("StepsAfterIt")] public int SubsequentStepCount { get; set; }
   // ReSharper restore PropertyCanBeMadeInitOnly.Global
}

public interface INumberedTessage
{
   int Number { get; }
}

public class UnorderedStep : Remotable.ExactlyOnce.Tommand, INumberedTessage
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public UnorderedStep() {}
   public UnorderedStep(int number) => Number = number;

   // ReSharper disable once PropertyCanBeMadeInitOnly.Global serialization...
   public int Number { get; set; }
}

public class OrderedStep : Remotable.ExactlyOnce.Tommand, INumberedTessage
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public OrderedStep() {}
   public OrderedStep(int number) => Number = number;

   // ReSharper disable once PropertyCanBeMadeInitOnly.Global serialization...
   public int Number { get; set; }
}

public class KeyedStep : Remotable.ExactlyOnce.Tommand, INumberedTessage
{
   bool _failDeserialization;

   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public KeyedStep() {}
   public KeyedStep(int number, string? key)
   {
      Number = number;
      Key = key;
   }

   public static KeyedStep CreateUndeserializable(int number, string key) => new(number, key) { _failDeserialization = true };

   // ReSharper disable PropertyCanBeMadeInitOnly.Global serialization...
   public int Number { get; set; }
   public string? Key { get; set; }
   // ReSharper restore PropertyCanBeMadeInitOnly.Global

   // ReSharper disable once UnusedMember.Global Used by the serializer.
   [JsonPropertyName("NoEndpointCanDeserializeIt")] public bool IsUndeserializable
   {
      get => _failDeserialization;
      set => _failDeserialization = value ? throw IntentionalDeserializationFailureException.CreateForUndeserializableTommand() : value;
   }
}

public sealed class KeyedOutsideStep(int number, string? key) : IAtLeastOnceTommand, INumberedTessage
{
   public int Number { get; } = number;
   public string? Key { get; } = key;
   public TessageId Id { get; } = TessageId.New();
}

public class UnorderedTommand : Remotable.ExactlyOnce.Tommand, INumberedTessage
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public UnorderedTommand() {}
   public UnorderedTommand(int number) => Number = number;

   // ReSharper disable once PropertyCanBeMadeInitOnly.Global serialization...
   public int Number { get; set; }
}

public interface IHandlingOrderTevent : IExactlyOnceTevent, INumberedTessage
{
   interface Unordered : IHandlingOrderTevent;

   interface WithOrderedHandler : IHandlingOrderTevent;
}

public class UnorderedTevent : IHandlingOrderTevent.Unordered
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public UnorderedTevent() {}
   public UnorderedTevent(int number) => Number = number;

   // ReSharper disable PropertyCanBeMadeInitOnly.Global serialization...
   public TessageId Id { get; set; } = TessageId.New();
   public int Number { get; set; }
   // ReSharper restore PropertyCanBeMadeInitOnly.Global
}

public class TeventWithOrderedHandler : IHandlingOrderTevent.WithOrderedHandler
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public TeventWithOrderedHandler() {}
   public TeventWithOrderedHandler(int number) => Number = number;

   // ReSharper disable PropertyCanBeMadeInitOnly.Global serialization...
   public TessageId Id { get; set; } = TessageId.New();
   public int Number { get; set; }
   // ReSharper restore PropertyCanBeMadeInitOnly.Global
}

public interface INamedTessage
{
   string Name { get; }
}

public class OneSecondTransactionTimeoutStep : Remotable.ExactlyOnce.Tommand, INamedTessage
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public OneSecondTransactionTimeoutStep() {}
   public OneSecondTransactionTimeoutStep(string name) => Name = name;

   // ReSharper disable once PropertyCanBeMadeInitOnly.Global serialization...
   public string Name { get; set; } = "";
}

public class OneSecondTransactionTimeoutTommand : Remotable.ExactlyOnce.Tommand, INamedTessage
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public OneSecondTransactionTimeoutTommand() {}
   public OneSecondTransactionTimeoutTommand(string name) => Name = name;

   // ReSharper disable once PropertyCanBeMadeInitOnly.Global serialization...
   public string Name { get; set; } = "";
}

public interface ITransactionTimeoutTevent : IExactlyOnceTevent, INamedTessage
{
   interface WithOneSecondTimeoutForAllHandlers : ITransactionTimeoutTevent;

   interface WithOneSecondTimeoutForOneHandler : ITransactionTimeoutTevent;
}

public class OneSecondTransactionTimeoutTevent : ITransactionTimeoutTevent.WithOneSecondTimeoutForAllHandlers
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public OneSecondTransactionTimeoutTevent() {}
   public OneSecondTransactionTimeoutTevent(string name) => Name = name;

   // ReSharper disable PropertyCanBeMadeInitOnly.Global serialization...
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
   // ReSharper restore PropertyCanBeMadeInitOnly.Global
}

public class TeventWithOneSecondTimeoutHandler : ITransactionTimeoutTevent.WithOneSecondTimeoutForOneHandler
{
   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public TeventWithOneSecondTimeoutHandler() {}
   public TeventWithOneSecondTimeoutHandler(string name) => Name = name;

   // ReSharper disable PropertyCanBeMadeInitOnly.Global serialization...
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
   // ReSharper restore PropertyCanBeMadeInitOnly.Global
}

public class DedicatedThreadCompletionStep : Remotable.ExactlyOnce.Tommand;

public interface ITaskCompletionTevent : IExactlyOnceTevent
{
   interface WithFirstHandlerCompletingOnDedicatedThread : ITaskCompletionTevent;
}

public class DedicatedThreadFirstHandlerCompletionTevent : ITaskCompletionTevent.WithFirstHandlerCompletingOnDedicatedThread
{
   // ReSharper disable once PropertyCanBeMadeInitOnly.Global serialization...
   public TessageId Id { get; set; } = TessageId.New();
}
