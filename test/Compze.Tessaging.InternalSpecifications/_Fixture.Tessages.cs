using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.TypeIdentifiers.DependencyInjection;

[assembly: AssemblyTypeMapper(typeof(Compze.Tessaging.InternalSpecifications.AssemblyTypeMapper))]

// ReSharper disable ClassNeverInstantiated.Global
namespace Compze.Tessaging.InternalSpecifications;

public class TueryResult
{
   public string Message { get; set; } = "";
}

public class DisconnectedPeerTuery : Remotable.NonTransactional.Tueries.Tuery<TueryResult>;

public interface INumberTevent : IRemotableTevent
{
   int SequenceNumber { get; }

   interface Published : INumberTevent;
}

public class SequencedBestEffortTevent : INumberTevent.Published
{
   public int SequenceNumber { get; set; }
}

public sealed class NonTransactionalTommand : IAtLeastOnceTommand
{
   public TessageId Id { get; } = TessageId.New();
}

public class OrderedTommand : Remotable.ExactlyOnce.Tommand;

public interface IOrderedTevent : IExactlyOnceTevent
{
   interface Published : IOrderedTevent;
}

public class OrderedTevent : IOrderedTevent.Published
{
   public TessageId Id { get; set; } = TessageId.New();
}

public interface ICollectionTevent<out TCollection> : IRemotableTevent where TCollection : ICollection<object>;

public class CollectionTevent : ICollectionTevent<IReading[]>;

public interface IReading
{
   double Value { get; }
}

public interface IMeasurementTevent<out TValues> : IRemotableTevent;

public class MeasurementTevent : IMeasurementTevent<int[]>;

public class TextTommand : Remotable.ExactlyOnce.Tommand
{
   public string Text { get; set; } = "";
}

#pragma warning disable CA1812 // Instantiated via reflection through the [assembly: AssemblyTypeMapper(typeof(...))] attribute.
class AssemblyTypeMapper : IAssemblyTypeMapper
{
   internal const string RetiredOrderedTeventId = "b0d97c36-5e21-4f8a-9a4d-16e3f7c2058b";

   public void Map(IAssemblyTypeMappingRegistrar map)
      => map.Map<DisconnectedPeerTuery>("4b0e7d92-5c1a-4e83-9f27-6d38a0b45c19")
            .Map<PreCrashTommand>("7c2f4a81-9d36-4b58-8e07-1f65c3a92d40")
            .Map<PersistentlyFailingTommand>("e4a7c2d9-6b15-4f83-a0d6-92c8b5f31e70")
            .Map<OpenTransactionTommand>("2fafd23c-e4cf-4fa4-8d2a-0b7917ca090c")
            .Map<UnacknowledgedTommand>("a488b337-289b-4f19-9adc-fa121de6b1af")
            .Map<INumberTevent>("170d8a8f-ad59-4968-bb0e-147e4d477986")
            .Map<INumberTevent.Published>("9f31c0a7-6b2e-4854-a1d9-38e7052bc46f")
            .Map<SequencedBestEffortTevent>("2e8b56c3-1a94-4d07-b3f8-5c60d729ae13")
            .Map<NonTransactionalTommand>("645a64b0-9909-4f4b-946c-af8ceba92736")
            .Map<OrderedTommand>("b29ce731-2c15-4ea2-91b2-8bc109cb11df")
            .Map<IOrderedTevent>("ca4e9c0d-16d1-4a5d-861e-ade43c6a3a9f")
            .Map<IOrderedTevent.Published>("df8f9cc3-5f7b-451e-8098-ae3425e746ef")
            .Map<OrderedTevent>("e2e3624c-64e5-4fd1-9ebc-45a5928754a0")
            .ReadRetiredTypeAs<OrderedTevent>(RetiredOrderedTeventId)
            .MapOpenGeneric(typeof(ICollectionTevent<>), "4ed57a97-7a80-4a18-b4e2-bcea40b2811d")
            .Map<IReading>("379444b3-7081-4a15-ae5c-62ea32786468")
            .Map<CollectionTevent>("1ace3125-9943-4bdf-85fe-a12576bec6f4")
            .MapOpenGeneric(typeof(IMeasurementTevent<>), "604d38b0-15a4-4198-a44a-83933a92327c")
            .Map<MeasurementTevent>("09171d8a-29b7-4dbb-adf1-50543a17e991")
            .Map<TextTommand>("915a0fe0-f5a7-437b-bdf2-95e3311a39d1");
}

static class TessagingInternalSpecificationTypeMappings
{
   extension(IComponentRegistrar @this)
   {
      public IComponentRegistrar RequireTessagingInternalSpecificationTypeMappings()
         => @this.RequireMappedTypesFromAssemblyContaining<AssemblyTypeMapper>();
   }
}
