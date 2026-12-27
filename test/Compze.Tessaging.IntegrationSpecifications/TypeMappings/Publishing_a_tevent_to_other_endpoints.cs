using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

// ReSharper disable InconsistentNaming for testing
#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.TypeMappings;

public class Publishing_a_tevent_to_other_endpoints : UniversalTestBase
{
#pragma warning disable CA2213 // Disposed in DisposeAsyncInternal through the base lifecycle, which the analyzer cannot see
   readonly TestingEndpointHost _host;
#pragma warning restore CA2213
   readonly BestEffortEndpoint _endpoint;

   public Publishing_a_tevent_to_other_endpoints()
   {
      _host = MatrixEndpointHost.Create();
      _endpoint = _host.RegisterEndpoint(new PublishingEndpoint());
   }

   protected override async Task InitializeAsyncInternal() => await _host.StartAsync();

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   void Publish(ITevent tevent) =>
      _endpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(tevent));

   [PCT] public void succeeds_for_a_tevent_whose_type_closure_the_endpoint_maps() => Publish(new SampleBestEffortTevent());

   [PCT] public void throws_for_a_tevent_with_a_supertype_the_endpoint_does_not_map_naming_that_supertype_and_its_assembly() =>
      Invoking(() => Publish(new TeventWithUnmappedSupertype())).Must().Throw<InvalidOperationException>()
                                                                          .Which.Message.Must().Contain($"no type mapping for {typeof(IUnmappedTevent).FullName}, from the assembly Compze.Tessaging.IntegrationSpecifications");

   [PCT] public void throws_for_a_tevent_whose_type_closure_has_a_contravariant_type_parameter() =>
      Invoking(() => Publish(new ContravariantTevent())).Must().Throw<InvalidOperationException>()
                                                         .Which.Message.Must().Contain("is contravariant");

   [PCT] public void succeeds_for_a_tevent_with_a_type_parameter_whose_constraint_names_the_parameter_itself() => Publish(new SelfConstrainedTevent());

   [PCT] public void succeeds_for_a_tevent_with_a_type_parameter_whose_constraint_names_the_parameter_itself_as_the_argument_of_a_contravariant_type_parameter() => Publish(new ComparableTevent());

   [PCT] public void succeeds_for_a_tevent_with_a_type_parameter_constrained_to_types_with_a_parameterless_constructor() => Publish(new ConstructibleTevent());

   [PCT] public void succeeds_for_a_tevent_with_a_type_parameter_whose_constraint_names_another_type_parameter() => Publish(new PairTevent());

   [PCT] public void succeeds_although_the_endpoint_does_not_map_a_type_that_a_constraint_on_a_type_parameter_around_it_makes_impossible() => Publish(new LetterBoxTevent());

   [PCT] public void succeeds_although_the_endpoint_does_not_map_an_interface_that_a_constraint_naming_the_type_parameter_itself_makes_impossible() => Publish(new EntityTevent());

   [PCT] public void throws_for_a_type_the_endpoint_does_not_map_that_can_be_the_argument_of_a_constrained_type_parameter() =>
      AssertPublishingThrowsNamingUnmappedType<UnmappedMail>(new ConstructibleTeventWithUnmappedBaseClass());

   [PCT] public void throws_for_a_type_the_endpoint_does_not_map_that_can_be_a_type_argument_only_together_with_another_argument_for_the_type_parameter_that_its_constraint_names() =>
      AssertPublishingThrowsNamingUnmappedType<IUnmappedSigned>(new PairTeventWithUnmappedInterface());

   [PCT] public void throws_for_a_type_the_endpoint_does_not_map_that_a_constraint_makes_impossible_in_one_of_the_tevents_interfaces_but_not_in_another() =>
      AssertPublishingThrowsNamingUnmappedType<UnmappedMail>(new BoxAndLetterBoxTevent());

   [PCT] public void throws_for_a_type_the_endpoint_does_not_map_that_can_be_an_argument_only_of_a_type_that_violates_the_constraint_with_its_present_argument() =>
      AssertPublishingThrowsNamingUnmappedType<UnmappedMail>(new ConversionTevent());

   [PCT] public void throws_for_a_supertype_of_the_element_type_of_an_array_that_the_endpoint_does_not_map() =>
      AssertPublishingThrowsNamingUnmappedType<UnmappedMail>(new LetterListTevent());

   [PCT] public void throws_for_a_supertype_of_the_element_type_of_an_array_with_two_dimensions_that_the_endpoint_does_not_map() =>
      AssertPublishingThrowsNamingUnmappedType<UnmappedMail>(new LetterGridTevent());

   [PCT] public void throws_for_a_supertype_of_the_element_type_of_an_array_of_arrays_that_the_endpoint_does_not_map() =>
      AssertPublishingThrowsNamingUnmappedType<UnmappedMail>(new LetterListOfListsTevent());

   [PCT] public void throws_for_a_supertype_of_a_type_argument_of_the_element_type_of_an_array_that_the_endpoint_does_not_map() =>
      AssertPublishingThrowsNamingUnmappedType<UnmappedMail>(new LetterBoxListTevent());

   [PCT] public void throws_for_a_supertype_of_the_element_type_of_an_array_constrained_to_collections_of_it_that_the_endpoint_does_not_map() =>
      AssertPublishingThrowsNamingUnmappedType<UnmappedMail>(new MailCollectionTevent());

   [PCT] public void succeeds_although_the_endpoint_does_not_map_a_supertype_of_the_element_type_of_an_array_that_a_constraint_makes_impossible() => Publish(new LetterCollectionTevent());

   void AssertPublishingThrowsNamingUnmappedType<TUnmapped>(ITevent tevent) =>
      Invoking(() => Publish(tevent)).Must().Throw<InvalidOperationException>()
                                     .Which.Message.Must().Contain($"no type mapping for {typeof(TUnmapped).FullName}, from the assembly Compze.Tessaging.IntegrationSpecifications");

   class PublishingEndpoint : BestEffortEndpointDeclaration<PublishingEndpoint>, IEndpointIdentity
   {
      public static string Name => "PublishingEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("0C6B5E28-7F14-4A93-B2D8-6E41F09A3C75"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }
}
