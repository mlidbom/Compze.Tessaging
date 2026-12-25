using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

// ReSharper disable UnusedTypeParameter The variance of the type parameter is what the specifications are about.
#pragma warning disable CA1040 // Marker interfaces used for type-routing — a tevent's interface hierarchy IS its routing

namespace Compze.Tessaging.IntegrationSpecifications.TypeMappings;

public interface IIntegrationBestEffortTevent : IRemotableTevent;

public class IntegrationBestEffortTevent : IMyPriceTevent.Quoted, IIntegrationBestEffortTevent
{
   public int SequenceNumber { get; set; }
}

public class IntegrationTuery : Remotable.NonTransactional.Tueries.Tuery<string>;

public interface IUnmappedTevent : IRemotableTevent;

public class TeventWithUnmappedSupertype : IUnmappedTevent;

public interface IContravariantTevent<in TSomething> : IRemotableTevent;

public class ContravariantTevent : IContravariantTevent<IMyPriceTevent.Quoted>;
