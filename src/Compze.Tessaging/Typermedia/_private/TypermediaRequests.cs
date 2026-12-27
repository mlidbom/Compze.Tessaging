using Compze.TypeIdentifiers;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia._private;

class TypermediaRequests
{
   readonly TypermediaSerializer _serializer;
   readonly ITypeMap _typeMap;

   internal TypermediaRequests(TypermediaSerializer serializer, ITypeMap typeMap)
   {
      _serializer = serializer;
      _typeMap = typeMap;
   }

   internal TransportRequest CreateRequest(TransportRequestKind kind, ITypermediaTessage tessage, RemoteCallBudget budget) =>
      new(kind,
          (tessage as IAtMostOnceTessage)?.Id ?? TessageId.New(),
          _typeMap.GetId(tessage.GetType()),
          _serializer.SerializeTessage(tessage), budget: budget);

   internal TResult DeserializeResult<TResult>(ITypermediaTessage<TResult> tessage, string response) where TResult : class =>
      (TResult)_serializer.DeserializeResult(tessage.ResultType, response);
}
