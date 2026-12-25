using Compze.Tessaging.TessageTypes;

// ReSharper disable ClassNeverInstantiated.Global

namespace Compze.Tessaging.IntegrationSpecifications.InProcess;

#pragma warning disable CA1040 // Marker interfaces used for type-routing — a tevent's interface hierarchy IS its routing
public interface IMyGreetingTevent : ITevent
{
   interface Requested : IMyGreetingTevent;

   interface SpeciallyRequested : Requested;
}

public interface IMyWeatherTevent : ITevent
{
   interface Changed : IMyWeatherTevent;
}
#pragma warning restore CA1040

class MySpecialGreetingRequestedTevent : IMyGreetingTevent.SpeciallyRequested;

public interface IMyNumberTevent : ITevent
{
   int SequenceNumber { get; }

   interface Published : IMyNumberTevent;
}

class MyNumberedTevent(int sequenceNumber) : IMyNumberTevent.Published
{
   public int SequenceNumber { get; } = sequenceNumber;
}

public class MyGreeting
{
   public string Message { get; set; } = "";
}

public class MyStrictlyLocalGreetingTuery : StrictlyLocal.Tueries.StrictlyLocalTuery<MyStrictlyLocalGreetingTuery, MyGreeting>
{
   public string Name { get; set; } = "";
}

public class MyStrictlyLocalRegisterGreeterTommand : StrictlyLocal.Tommands.StrictlyLocalTommand
{
   public string Name { get; set; } = "";
}

sealed class RegisteredGreeterCount(int value)
{
   internal int Value { get; } = value;
}

class MyStrictlyLocalRegisterGreeterReturningTotalCountTommand : StrictlyLocal.Tommands.StrictlyLocalTommand<RegisteredGreeterCount>
{
   public string Name { get; init; } = "";
}
