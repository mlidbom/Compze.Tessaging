using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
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

public class The_type_closure_stored_with_a_held_tevent_that_has_an_array_as_type_argument : UniversalTestBase
{
   readonly IDependencyInjectionContainer _container;

   public The_type_closure_stored_with_a_held_tevent_that_has_an_array_as_type_argument()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RequireTessagingInternalSpecificationTypeMappings()
             .RequireMappedTypesFromAssemblyContaining<IExactlyOnceTevent>()
             .Register(TeventTypeClosures.RegisterWith);
      _container = builder.Build();
   }

   protected override async Task DisposeAsyncInternal() => await _container.DisposeAsync();

   bool CanBeMatchedBy<TTevent, TSubscription>() where TTevent : IRemotableTevent where TSubscription : IRemotableTevent
   {
      var typeMap = _container.RootResolver.Resolve<ITypeMap>();
      var closure = _container.RootResolver.Resolve<TeventTypeClosures>().GetTypeClosure(typeof(PublisherTevent<TTevent>));
      return closure.CanBeMatchedByAny([typeMap.GetId(typeof(IPublisherTevent<TSubscription>)).CanonicalString], typeMap);
   }

   [PCT] public void could_be_matched_by_a_subscription_with_an_array_of_objects_when_the_element_type_is_an_interface() => CanBeMatchedBy<CollectionTevent, ICollectionTevent<object[]>>().Must().BeTrue();
   [PCT] public void could_be_matched_by_a_subscription_with_an_interface_that_an_array_of_a_supertype_implements() => CanBeMatchedBy<CollectionTevent, ICollectionTevent<ICollection<object>>>().Must().BeTrue();
   [PCT] public void could_be_matched_by_a_subscription_with_an_array_of_the_unsigned_type_of_its_integers() => CanBeMatchedBy<MeasurementTevent, IMeasurementTevent<uint[]>>().Must().BeTrue();
   [PCT] public void could_not_be_matched_by_a_subscription_with_an_array_of_another_type() => CanBeMatchedBy<MeasurementTevent, IMeasurementTevent<string[]>>().Must().BeFalse();
}
