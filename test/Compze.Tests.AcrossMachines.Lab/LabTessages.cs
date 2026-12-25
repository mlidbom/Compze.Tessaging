using System.Text.Json.Serialization;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

[assembly: AssemblyTypeMapper(typeof(Compze.Tests.AcrossMachines.Lab.AssemblyTypeMapper))]

namespace Compze.Tests.AcrossMachines.Lab;

public sealed class LabEndpointIdentity : IEndpointIdentity
{
   public static string Name => "AcrossMachinesLabEndpoint";
   public static EndpointId Id { get; } = new(Guid.Parse("0a244dfa-1bd7-47a4-ba2a-7681427d47d4"));
}

public sealed class ConversingEndpointIdentity : IEndpointIdentity
{
   public static string Name => "AcrossMachinesLabConversingEndpoint";
   public static EndpointId Id { get; } = new(Guid.Parse("c5b7e0a3-4d19-4f6e-8a02-9e3b1d6f7c84"));
}

public class RemoteLabTuery : Remotable.NonTransactional.Tueries.Tuery<LabResponse>
{
   public RemoteLabTuery(int responsePayloadCharacters, TimeSpan responseDelay)
   {
      ResponsePayloadCharacters = responsePayloadCharacters;
      ResponseDelay = responseDelay;
   }

   [JsonPropertyName("AnswerPayloadCharacters")] public int ResponsePayloadCharacters { get; private set; }

   [JsonPropertyName("AnswerAfter")] public TimeSpan ResponseDelay { get; private set; }
}

public class LabResponse
{
   public LabResponse(string respondingMachine, string payload)
   {
      RespondingMachine = respondingMachine;
      Payload = payload;
   }

   [JsonPropertyName("AnsweredByMachine")] public string RespondingMachine { get; private set; }

   public string Payload { get; private set; }
}

#pragma warning disable CA1812 // Instantiated via reflection through the [assembly: AssemblyTypeMapper(typeof(...))] attribute.
class AssemblyTypeMapper : IAssemblyTypeMapper
{
   public void Map(IAssemblyTypeMappingRegistrar map) =>
      map.Map<RemoteLabTuery>("69fea2cf-ce17-4e36-a460-275c17f38af1");
}
