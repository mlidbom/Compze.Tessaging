using Compze.Tessaging;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;

// ReSharper disable ClassNeverInstantiated.Global
// ReSharper disable once UnusedAutoPropertyAccessor.Local

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles
#pragma warning disable CA1724  // Type names should not match namespaces
#pragma warning  disable CA1812 // Avoid uninstantiated internal classes # used via reflection
#pragma warning  disable CA1812 // Avoid uninstantiated internal classes # used via reflection

namespace Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

public class SampleTommandResult;

public class SampleAtMostOnceTypermediaTommandWithResult : Remotable.AtMostOnce.AtMostOnceTypermediaTommand<SampleTommandResult>
{
   SampleAtMostOnceTypermediaTommandWithResult() {}
   public static SampleAtMostOnceTypermediaTommandWithResult Create() => new() { Id = TessageId.New() };
}

public class SampleTueryResult;
public class SampleTuery : Remotable.NonTransactional.Tueries.Tuery<SampleTueryResult>;

public class SampleExactlyOnceTevent : IPaymentTevent.Received
{
   public TessageId Id { get; private set; } = TessageId.New();
}

public interface IPaymentTevent : IExactlyOnceTevent
{
   interface Received : IPaymentTevent;
}
public class SampleExactlyOnceTommand : Remotable.ExactlyOnce.Tommand;

public class RemoteExactlyOnceTommand : Remotable.ExactlyOnce.Tommand;

public class UnhandledExactlyOnceTommand : Remotable.ExactlyOnce.Tommand;

public interface IPriceTevent : IRemotableTevent
{
   int SequenceNumber { get; }

   interface Quoted : IPriceTevent;
}

public class SampleBestEffortTevent : IPriceTevent.Quoted
{
   public int SequenceNumber { get; set; }
}

public class ReceivePaymentTommand : Remotable.AtMostOnce.AtMostOnceTypermediaTommand
{
   ReceivePaymentTommand() {}
   public static ReceivePaymentTommand Create() => new() { Id = TessageId.New() };
}

public interface IShopTevent<out T> : IPublisherTevent<T> where T : IPaymentTevent;

public class ShopTevent<T>(T tevent) : PublisherTevent<T>(tevent), IShopTevent<T> where T : IPaymentTevent;
