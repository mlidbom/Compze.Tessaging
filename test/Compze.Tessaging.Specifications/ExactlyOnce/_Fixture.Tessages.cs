using System.Collections.Concurrent;
using System.Text.Json.Serialization;
using Compze.Tessaging.TessageTypes;

// ReSharper disable PropertyCanBeMadeInitOnly.Global serialization...
// ReSharper disable MemberCanBeInternal serialization...

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class NumberedExactlyOnceTommand : Remotable.ExactlyOnce.Tommand
{
   bool _failDeserialization;

   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public NumberedExactlyOnceTommand() {}
   public NumberedExactlyOnceTommand(int number) => Number = number;

   public static NumberedExactlyOnceTommand CreateUndeserializable(int number) => new(number) { _failDeserialization = true };

   public int Number { get; set; }

   // ReSharper disable once UnusedMember.Global Used by the serializer.
   [JsonPropertyName("NoEndpointCanDeserializeIt")] public bool IsUndeserializable
   {
      get => _failDeserialization;
      set => _failDeserialization = value ? throw IntentionalDeserializationFailureException.CreateForUndeserializableTommand() : value;
   }
}

public interface INumberTevent : IExactlyOnceTevent
{
   int Number { get; }

   interface Published : INumberTevent;
}

public class NumberedExactlyOnceTevent : INumberTevent.Published
{
   static readonly ConcurrentDictionary<TessageId, byte> TeventIdsPendingDeserializationFailure = new();

   // ReSharper disable once UnusedMember.Global Used by the serializer.
   public NumberedExactlyOnceTevent() {}
   public NumberedExactlyOnceTevent(int number) => Number = number;

   public static NumberedExactlyOnceTevent CreateWithFirstDeserializationFailure(int number)
   {
      var tevent = new NumberedExactlyOnceTevent(number);
      TeventIdsPendingDeserializationFailure.TryAdd(tevent.Id, 0);
      return tevent;
   }

   public TessageId Id
   {
      get;
      set
      {
         if(TeventIdsPendingDeserializationFailure.TryRemove(value, out _)) throw new IntentionalDeserializationFailureException(value);
         field = value;
      }
   } = TessageId.New();

   public int Number { get; set; }
}

public class IntentionalDeserializationFailureException : Exception
{
   public IntentionalDeserializationFailureException(TessageId teventId) : base($"Intentional failure of the first deserialization of tevent {teventId}") {}

   IntentionalDeserializationFailureException(string message) : base(message) {}

   internal static IntentionalDeserializationFailureException CreateForUndeserializableTommand() =>
      new("Intentional failure of the deserialization of a tommand no endpoint can deserialize");
}

public class IntentionalHandlerFailureException(int tommandNumber, int attemptNumber)
   : Exception($"Intentional failure of handling attempt {attemptNumber} of tommand {tommandNumber}")
{
   public int TommandNumber { get; } = tommandNumber;
}

public class IntentionalAdministrationObserverFailureException()
   : Exception("Intentional failure of the Receiver's observer of administration tevents");
