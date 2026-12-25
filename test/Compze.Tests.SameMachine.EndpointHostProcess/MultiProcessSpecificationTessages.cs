using System.Text.Json.Serialization;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

[assembly: AssemblyTypeMapper(typeof(Compze.Tests.SameMachine.EndpointHostProcess.AssemblyTypeMapper))]

#pragma warning disable CA1040 //The best-effort tevents are empty marker interfaces by design: their type IS the routed contract.

namespace Compze.Tests.SameMachine.EndpointHostProcess;

public sealed class EndpointHostProcessEndpointIdentity : IEndpointIdentity
{
   public static string Name => "EndpointHostProcess";
   public static EndpointId Id { get; } = new(Guid.Parse("70B8F9BE-6A66-4F8D-BD55-0C05DBCBB2C0"));
}

public sealed class SpecificationProcessEndpointIdentity : IEndpointIdentity
{
   public static string Name => "SpecificationEndpoint";
   public static EndpointId Id { get; } = new(Guid.Parse("3E9D47B2-6C81-4F5A-A920-8D47C1E6B053"));
}

public class HostProcessTommand : Remotable.ExactlyOnce.Tommand;

public class SpecificationReplyTommand : Remotable.ExactlyOnce.Tommand;

public interface ISpecificationProcessTevent : IRemotableTevent
{
   interface Published : ISpecificationProcessTevent;
}

public class SpecificationProcessTevent : ISpecificationProcessTevent.Published;

public interface IEndpointHostProcessTevent : IRemotableTevent
{
   interface ReplyPublished : IEndpointHostProcessTevent;

   interface NumberPublished : IEndpointHostProcessTevent
   {
      int Number { get; }
   }
}

public class HostProcessReplyTevent : IEndpointHostProcessTevent.ReplyPublished;

public class HostEndpointIdentityTuery : Remotable.NonTransactional.Tueries.Tuery<ResponderIdentity>;

public class ResponderIdentity(string responderName)
{
   [JsonPropertyName("AnsweredBy")] public string ResponderName { get; private set; } = responderName;
}

public class HostProcessResultTommand : Remotable.AtMostOnce.AtMostOnceTypermediaTommand<HostProcessTommandResult>;

public class HostProcessTommandResult(string executedBy)
{
   public string ExecutedBy { get; private set; } = executedBy;
}

public class HostProcessVoidTommand : Remotable.AtMostOnce.AtMostOnceTypermediaTommand;

public class NonRespondingHostTuery : Remotable.NonTransactional.Tueries.Tuery<ResponderIdentity>;

public class NumberedHostProcessTevent(int number) : IEndpointHostProcessTevent.NumberPublished
{
   public int Number { get; private set; } = number;
}

public class SpecificationReadinessTuery : Remotable.NonTransactional.Tueries.Tuery<ResponderIdentity>;

public class RespondingProcessTuery : Remotable.NonTransactional.Tueries.Tuery<ResponderIdentity>;

public class ProcessKillingTuery(int processToKill) : Remotable.NonTransactional.Tueries.Tuery<ResponderIdentity>
{
   public int ProcessToKill { get; } = processToKill;
}

#pragma warning disable CA1812 // Instantiated via reflection through the [assembly: AssemblyTypeMapper(typeof(...))] attribute.
class AssemblyTypeMapper : IAssemblyTypeMapper
{
   public void Map(IAssemblyTypeMappingRegistrar map) =>
      map.Map<HostProcessTommand>("6f6a2f4e-90a2-40ec-a9c9-3f5b9d0d13c8")
         .Map<SpecificationReplyTommand>("2c19b90b-93cd-4a0a-a4bd-4a19a11c7d29")
         .Map<ExternalStepTommand>("3369020e-f5db-4a63-ad74-606c2baf4ac6")
         .Map<ScheduleDeadline>("9e1d114e-4824-4bd0-8784-0f5557e44c92")
         .Map<IDeadlineTevent>("9dc77ea8-3629-45d9-bbf3-705cc68eaeaf")
         .Map<IDeadlineTevent.Elapsed>("3d19854e-9951-46cf-aedf-bd086f8f97fa")
         .Map<ScheduledDeadline>("0fae4a0f-711a-4cdc-918e-dbb56dc91f34")
         .Map<ISpecificationProcessTevent>("a7ad0a87-74f9-4299-9911-33835c59f9eb")
         .Map<ISpecificationProcessTevent.Published>("9e4f6c1d-2a8b-4b53-8f6a-71d90c24e5b7")
         .Map<SpecificationProcessTevent>("d17b3e58-4c96-4f02-9d3b-8a65f1c40e29")
         .Map<IEndpointHostProcessTevent>("039e537c-194f-4cd8-b055-6f7fa9c7ffa1")
         .Map<IEndpointHostProcessTevent.ReplyPublished>("4b82d9f6-7e15-4a6c-b0d8-3c59e21a7f84")
         .Map<HostProcessReplyTevent>("f3a61c07-95d4-4e38-a2b7-60c8d51e94f3")
         .Map<HostEndpointIdentityTuery>("8c5e02d9-46b7-4f1a-9e83-27d1b60c48f5")
         .Map<HostProcessResultTommand>("edbc4e7f-8523-475c-badf-29092049773f")
         .Map<HostProcessVoidTommand>("e05edacc-a613-4442-bc71-39af2e6b4a0a")
         .Map<NonRespondingHostTuery>("9605d94a-961f-4204-b2cb-2ae37b9b9763")
         .Map<IEndpointHostProcessTevent.NumberPublished>("5c1e7a93-2f48-4d6b-9e0a-8b37f6d21c45")
         .Map<NumberedHostProcessTevent>("e8b4d2f1-6a39-4c57-b1e0-93f7a2c58d16")
         .Map<SpecificationReadinessTuery>("1d9f6b3e-8c24-4a71-a5e8-6f02b9d47c3a")
         .Map<RespondingProcessTuery>("b6e1f4a8-3d27-4c95-8a0e-52c7d9f16e3b")
         .Map<ProcessKillingTuery>("9a6c4693-4997-4ef3-aa45-ab367cf6dae6");
}
