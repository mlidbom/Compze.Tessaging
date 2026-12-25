using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;
using Compze.TypeIdentifiers.DependencyInjection;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public class The_type_closure_stored_with_a_held_tevent : UniversalTestBase
{
   const string RemovedTypeId = "4be0a6d2-91f7-4c38-ae15-70d3c8b29f64, 0";

   readonly IDependencyInjectionContainer _container;
   readonly ITypeMap _typeMap;
   readonly TeventTypeClosure _closure;

   public The_type_closure_stored_with_a_held_tevent()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RequireTessagingInternalSpecificationTypeMappings()
             .RequireMappedTypesFromAssemblyContaining<IExactlyOnceTevent>()
             .Register(TeventTypeClosures.RegisterWith);
      _container = builder.Build();
      _typeMap = _container.RootResolver.Resolve<ITypeMap>();
      _closure = _container.RootResolver.Resolve<TeventTypeClosures>().GetTypeClosure(typeof(PublisherTevent<OrderedTevent>));
   }

   protected override async Task DisposeAsyncInternal() => await _container.DisposeAsync();

   string GetTypeId<T>() => _typeMap.GetId(typeof(T)).CanonicalString;

   string GetSubscriptionTypeId(string teventTypeId) => GetTypeId<IPublisherTevent<OrderedTevent>>().Replace(GetTypeId<OrderedTevent>(), teventTypeId, StringComparison.Ordinal);

   bool CouldBeMatchedBy(params IReadOnlyList<string> advertisedTypeIds) => _closure.CouldBeMatchedByAnyOf(advertisedTypeIds, _typeMap);

   [PCT] public void could_be_matched_by_a_subscription_to_the_tevents_class() => CouldBeMatchedBy(GetTypeId<IPublisherTevent<OrderedTevent>>()).Must().BeTrue();
   [PCT] public void could_be_matched_by_a_subscription_to_an_interface_of_the_tevent() => CouldBeMatchedBy(GetTypeId<IPublisherTevent<IOrderedTevent>>()).Must().BeTrue();
   [PCT] public void could_be_matched_by_one_such_subscription_among_others() => CouldBeMatchedBy(GetTypeId<OrderedTommand>(), GetTypeId<IPublisherTevent<INumberTevent>>(), GetTypeId<IPublisherTevent<IOrderedTevent>>()).Must().BeTrue();
   [PCT] public void could_not_be_matched_by_a_subscription_to_another_tevent() => CouldBeMatchedBy(GetTypeId<IPublisherTevent<INumberTevent>>()).Must().BeFalse();
   [PCT] public void could_not_be_matched_by_a_tommand() => CouldBeMatchedBy(GetTypeId<OrderedTommand>()).Must().BeFalse();
   [PCT] public void could_not_be_matched_by_a_subscription_to_a_type_that_no_build_has_mapped() => CouldBeMatchedBy(GetSubscriptionTypeId(RemovedTypeId)).Must().BeFalse();
   [PCT] public void could_be_matched_by_a_subscription_to_the_id_that_the_tevents_class_had_before_another_was_merged_into_it() => CouldBeMatchedBy(GetSubscriptionTypeId($"{AssemblyTypeMapper.RetiredOrderedTeventId}, 0")).Must().BeTrue();
   [PCT] public void has_the_same_id_when_it_is_read_back_in_another_order() => new TeventTypeClosure(_closure.TypeIds.Order(StringComparer.Ordinal).Reverse()).Id.Must().Be(_closure.Id);

   [PCT] public void has_an_id_that_no_build_may_change() => new TeventTypeClosure(["a, 0", $"b[[{RemovedTypeId}]], 0"]).Id.Must().Be(Guid.Parse("2050930c-8b2b-f789-3563-6e9c286c48ef"));

   public class by_a_build_that_mapped_one_more_interface_of_the_tevent : The_type_closure_stored_with_a_held_tevent
   {
      readonly TeventTypeClosure _earlierClosure;
      public by_a_build_that_mapped_one_more_interface_of_the_tevent() => _earlierClosure = new TeventTypeClosure([.._closure.TypeIds, RemovedTypeId]);

      [PCT] public void could_be_matched_by_a_subscription_to_that_interface() => _earlierClosure.CouldBeMatchedByAnyOf([GetSubscriptionTypeId(RemovedTypeId)], _typeMap).Must().BeTrue();
      [PCT] public void has_another_id_than_the_closure_that_this_build_stores() => _earlierClosure.Id.Must().NotBe(_closure.Id);
   }

   public class by_a_build_from_before_the_tevents_class_was_merged_into_another : The_type_closure_stored_with_a_held_tevent
   {
      readonly TeventTypeClosure _earlierClosure;
      public by_a_build_from_before_the_tevents_class_was_merged_into_another() =>
         _earlierClosure = new TeventTypeClosure(_closure.TypeIds.Select(it => it == GetTypeId<OrderedTevent>() ? $"{AssemblyTypeMapper.RetiredOrderedTeventId}, 0" : it));

      [PCT] public void could_be_matched_by_a_subscription_to_the_class_it_was_merged_into() => _earlierClosure.CouldBeMatchedByAnyOf([GetTypeId<IPublisherTevent<OrderedTevent>>()], _typeMap).Must().BeTrue();
   }
}
