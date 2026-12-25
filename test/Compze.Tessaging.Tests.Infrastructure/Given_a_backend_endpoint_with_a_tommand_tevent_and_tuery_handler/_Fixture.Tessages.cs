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

public class MyTommandResult;

public class MyAtMostOnceTypermediaTommandWithResult : Remotable.AtMostOnce.AtMostOnceTypermediaTommand<MyTommandResult>
{
   MyAtMostOnceTypermediaTommandWithResult() {}
   public static MyAtMostOnceTypermediaTommandWithResult Create() => new() { Id = TessageId.New() };
}

public class MyTueryResult;
public class MyTuery : Remotable.NonTransactional.Tueries.Tuery<MyTueryResult>;

public class MyExactlyOnceTevent : IMyPaymentTevent.Received
{
   public TessageId Id { get; private set; } = TessageId.New();
}

public interface IMyPaymentTevent : IExactlyOnceTevent
{
   interface Received : IMyPaymentTevent;
}
public class MyExactlyOnceTommand : Remotable.ExactlyOnce.Tommand;

public class RemoteExactlyOnceTommand : Remotable.ExactlyOnce.Tommand;

public class MyUnhandledExactlyOnceTommand : Remotable.ExactlyOnce.Tommand;

public interface IMyPriceTevent : IRemotableTevent
{
   int SequenceNumber { get; }

   interface Quoted : IMyPriceTevent;
}

public class MyBestEffortTevent : IMyPriceTevent.Quoted
{
   public int SequenceNumber { get; set; }
}

public class MyReceivePaymentTommand : Remotable.AtMostOnce.AtMostOnceTypermediaTommand
{
   MyReceivePaymentTommand() {}
   public static MyReceivePaymentTommand Create() => new() { Id = TessageId.New() };
}

public interface IMyShopTevent<out T> : IPublisherTevent<T> where T : IMyPaymentTevent;

public class MyShopTevent<T>(T tevent) : PublisherTevent<T>(tevent), IMyShopTevent<T> where T : IMyPaymentTevent;
