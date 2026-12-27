using Compze.Tessaging.TessageTypes;

// ReSharper disable ClassNeverInstantiated.Global

namespace Compze.Tessaging.IntegrationSpecifications.InProcess;

#pragma warning disable CA1040 // Deliberate marker interfaces: a tevent is routed by its interfaces alone
public interface IGreetingTevent : ITevent
{
   interface Requested : IGreetingTevent;

   interface SpeciallyRequested : Requested;
}

public interface IWeatherTevent : ITevent
{
   interface Changed : IWeatherTevent;
}
#pragma warning restore CA1040

class SpecialGreetingRequestedTevent : IGreetingTevent.SpeciallyRequested;

public interface INumberTevent : ITevent
{
   int SequenceNumber { get; }

   interface Published : INumberTevent;
}

class NumberedTevent(int sequenceNumber) : INumberTevent.Published
{
   public int SequenceNumber { get; } = sequenceNumber;
}

public class Greeting
{
   public string Message { get; set; } = "";
}

public class GetGreetingStrictlyLocalTuery : StrictlyLocal.Tueries.StrictlyLocalTuery<GetGreetingStrictlyLocalTuery, Greeting>
{
   public string Name { get; set; } = "";
}

public class RegisterGreeterStrictlyLocalTommand : StrictlyLocal.Tommands.StrictlyLocalTommand
{
   public string Name { get; set; } = "";
}

sealed class RegisteredGreeterCount(int value)
{
   internal int Value { get; } = value;
}

class RegisterGreeterAndGetTotalCountStrictlyLocalTommand : StrictlyLocal.Tommands.StrictlyLocalTommand<RegisteredGreeterCount>
{
   public string Name { get; init; } = "";
}
