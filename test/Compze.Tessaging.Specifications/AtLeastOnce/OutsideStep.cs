using System.Text.Json.Serialization;
using Compze.Tessaging.Specifications.ExactlyOnce;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Specifications.AtLeastOnce;

public sealed class OutsideStep(int number) : IAtLeastOnceTommand
{
   bool _failDeserialization;

   public static OutsideStep CreateUndeserializable(int number) => new(number) { _failDeserialization = true };

   public int Number { get; } = number;
   public TessageId Id { get; } = TessageId.New();

   // ReSharper disable once UnusedMember.Global Used by the serializer.
   [JsonPropertyName("NoEndpointCanDeserializeIt")] public bool IsUndeserializable
   {
      get => _failDeserialization;
      set => _failDeserialization = value ? throw IntentionalDeserializationFailureException.CreateForUndeserializableTommand() : value;
   }
}
