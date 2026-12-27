using System.Diagnostics;
using Compze.TypeIdentifiers;
using Compze.DependencyInjection;
using Compze.Threading.Tasks;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.Typermedia._private;

static class TypermediaTransportServerRegistrar
{
   public static IComponentRegistrar TypermediaTransportServer(this IComponentRegistrar registrar)
      => registrar.Register(TypermediaRequestHandlers.RegisterWith);
}

class TypermediaRequestHandlers : ITransportRequestHandlerContribution
{
   public static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(
         Singleton.For<TypermediaRequestHandlers>()
                  .CreatedBy((EndpointId endpointId, TypermediaHandlerExecutor executor, TypermediaSerializer serializer, ITypeMap typeMap)
                                => new TypermediaRequestHandlers(endpointId, executor, serializer, typeMap)),
         Singleton.ForSet<ITransportRequestHandlerContribution>()
                  .CreatedBy((TypermediaRequestHandlers handlers) => handlers));

   readonly EndpointId _endpointId;
   readonly TypermediaHandlerExecutor _executor;
   readonly TypermediaSerializer _serializer;
   readonly ITypeMap _typeMap;

   public IReadOnlyDictionary<TransportRequestKind, TransportRequestHandler> RequestHandlers { get; }

   TypermediaRequestHandlers(EndpointId endpointId, TypermediaHandlerExecutor executor, TypermediaSerializer serializer, ITypeMap typeMap)
   {
      _endpointId = endpointId;
      _executor = executor;
      _serializer = serializer;
      _typeMap = typeMap;
      RequestHandlers = new Dictionary<TransportRequestKind, TransportRequestHandler>
      {
         [TransportRequestKind.TypermediaTuery] = async (request, call, _) =>
         {
            var tuery = Deserialize<ITuery<object>>(request);
            return PrepareResult(await _executor.ExecuteTueryAsync(tuery, call!).caf(), tuery.ResultType);
         },
         [TransportRequestKind.TypermediaTommandWithResult] = (request, call, _) =>
         {
            var tommand = Deserialize<IRemotableTypermediaTommand<object>>(request);
            return _executor.ExecuteTommandWithResultAsync(tommand, call!, result => PrepareResult(result, tommand.ResultType));
         },
         [TransportRequestKind.TypermediaVoidTommand] = async (request, call, _) =>
         {
            await _executor.ExecuteVoidTommandAsync(Deserialize<IRemotableTypermediaTommand>(request), call!).caf();
            return "";
         }
      };
   }

   internal string ExecuteSynchronously(TransportRequest request, RemoteCallLifetime? call, CancellationToken endpointForcedStop)
   {
      switch(request.Kind)
      {
         case TransportRequestKind.TypermediaTuery:
            var tuery = Deserialize<ITuery<object>>(request);
            return PrepareResult(_executor.ExecuteTuery(tuery, call!), tuery.ResultType);
         case TransportRequestKind.TypermediaTommandWithResult:
            var tommand = Deserialize<IRemotableTypermediaTommand<object>>(request);
            return _executor.ExecuteTommandWithResult(tommand, call!, result => PrepareResult(result, tommand.ResultType));
         case TransportRequestKind.TypermediaVoidTommand:
            _executor.ExecuteVoidTommand(Deserialize<IRemotableTypermediaTommand>(request), call!);
            return "";
         default:
            throw new UnreachableException($"The loopback sends no {request.Kind} request.");
      }
   }

#pragma warning disable CA1031 // The consumer's serializer and type map can throw anything. Each of the two catches classifies the failure by when it occurred: before the handler ran, or after.
   T Deserialize<T>(TransportRequest request) where T : ITypermediaTessage
   {
      try
      {
         var tessage = _serializer.DeserializeTessage(_typeMap.GetId(request.PayloadTypeIdString).Type, request.Body);
         tessage.AssertAddressedTo(_endpointId);
         return tessage is T expected ? expected : throw new InvalidDataException($"The payload of {request.Kind} must implement {typeof(T).Name}.");
      }
      catch(Exception failure) { throw new TypermediaRequestRejectedException(failure); }
   }

   string PrepareResult(object result, Type resultType)
   {
      //todo: A result-bearing handler that returns null isn't rejected: the serializer writes null. Rejecting it here, naming the
      //   request and its declared result type, would keep absence an explicit case of the result type, as recommended on
      //   2026-12-02 with the design of Option<T> and unions. Not built.
      try
      {
         return _serializer.SerializeResult(result, resultType);
      }
      catch(Exception failure) { throw new TypermediaHandlerFailureException(failure, isRetryable: false); }
   }
#pragma warning restore CA1031
}
