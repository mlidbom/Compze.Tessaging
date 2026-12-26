using System.Threading.Channels;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.UnitOfWork;

namespace Compze.Tessaging.IntegrationSpecifications.MovedTommandHandlers;

public abstract partial class MovedTommandHandlerSpecification
{
   protected sealed class HandlingEndpoint
   {
      readonly MovedTommandHandlerSpecification _specification;
      readonly Func<HandlingEndpoint, IExactlyOnceEndpointDeclaration> _createDeclaration;
      readonly Channel<string> _handled = Channel.CreateUnbounded<string>();
      ExactlyOnceEndpoint? _endpoint;

      internal HandlingEndpoint(MovedTommandHandlerSpecification specification, EndpointId id, Type exclusiveTueryType, Func<HandlingEndpoint, IExactlyOnceEndpointDeclaration> createDeclaration)
      {
         _specification = specification;
         Id = id;
         ExclusiveTueryType = exclusiveTueryType;
         _createDeclaration = createDeclaration;
      }

      internal EndpointId Id { get; }
      internal Type ExclusiveTueryType { get; }
      internal bool HandlesMovedTommand { get; private set; }

      internal async Task StartAsync(bool handlesMovedTommand = true)
      {
         HandlesMovedTommand = handlesMovedTommand;
         _endpoint = _specification._host.RegisterEndpoint(_createDeclaration(this));
         await _endpoint.StartAsync();
      }

      internal async Task StopAsync() => await _endpoint!.DisposeAsync(); //The endpoint can start again only when its process lock has been released, and only disposal releases it.

      internal async Task<IReadOnlyList<string>> AwaitNextHandledAsync(int count)
      {
         using var timeout = new CancellationTokenSource(TestTimeout);
         var handled = new List<string>();
         while(handled.Count < count) handled.Add(await _handled.Reader.ReadAsync(timeout.Token));
         return handled;
      }

      internal void RecordOnCommit(string tessage, IUnitOfWorkResolver unitOfWork) => unitOfWork.OnCommittedSuccessfully(() => _handled.Writer.TryWrite(tessage));
   }

   abstract class HandlingEndpointDeclaration<TIdentity>(HandlingEndpoint endpoint) : ExactlyOnceEndpointDeclaration<TIdentity> where TIdentity : IEndpointIdentity
   {
      readonly HandlingEndpoint _endpoint = endpoint;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle)
      {
         if(_endpoint.HandlesMovedTommand) handle.ForTommand((MovedTommand it, IUnitOfWorkResolver unitOfWork) => _endpoint.RecordOnCommit($"tommand {it.Number}", unitOfWork));
      }

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) =>
         handle.ForTevent((ISenderTevent.Published it, IUnitOfWorkResolver unitOfWork) => _endpoint.RecordOnCommit($"tevent {it.Number}", unitOfWork));
   }

   sealed class OriginalHandlerDeclaration(HandlingEndpoint endpoint) : HandlingEndpointDeclaration<OriginalHandlerDeclaration>(endpoint), IEndpointIdentity
   {
      public static string Name => "OriginalHandler";
      public static EndpointId Id { get; } = new(Guid.Parse("3b8e6f27-c40d-4a15-9d72-e6f1058ab3c9"));

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((OriginalHandlerTuery _) => new HandlerDescription { EndpointName = Name });
   }

   sealed class SuccessorDeclaration(HandlingEndpoint endpoint) : HandlingEndpointDeclaration<SuccessorDeclaration>(endpoint), IEndpointIdentity
   {
      public static string Name => "Successor";
      public static EndpointId Id { get; } = new(Guid.Parse("d19c5a80-62f7-4e3b-b058-47c2e9d6f01a"));

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((SuccessorTuery _) => new HandlerDescription { EndpointName = Name });
   }
}
