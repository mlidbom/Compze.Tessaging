using Compze.DependencyInjection;
using Compze.Threading.Tasks;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging.TessageTypes;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus._private.AtLeastOnce;

sealed class ReturnedTessages
{
   readonly TessagingSerializer _serializer;
   readonly (Type Type, string Body)[] _originalPayloads;
   IReadOnlyList<IAtLeastOnceTessage>? _firstDelivery;

   internal ReturnedTessages(TommandHandlerResult result, TessagingSerializer serializer)
   {
      _serializer = serializer;
      _firstDelivery = result.Tessages;
      _originalPayloads = [..result.Tessages.Select(it => (it.GetType(), serializer.SerializeTessage(it)))];
   }

   internal async Task PublishAndSendAsync(IUnitOfWorkResolver scope)
   {
      var tessages = _firstDelivery ?? _originalPayloads.Select(it => (IAtLeastOnceTessage)_serializer.DeserializeTessage(it.Type, it.Body));
      _firstDelivery = null;
      foreach(var tessage in tessages)
      {
         if(tessage is IExactlyOnceTevent tevent) await scope.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(tevent).caf();
         else await scope.Resolve<IUnitOfWorkTommandSender>().SendAsync((IAtLeastOnceTommand)tessage).caf();
      }
   }
}
