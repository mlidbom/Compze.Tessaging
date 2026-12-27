using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging.TessageTypes;
using Compze.Threading.ResourceAccess;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   sealed class FailureNotificationRepublisher : IDisposable
   {
      const int PageSize = 100;
      const string TaskName = "Republishing the tessages marked failed";

      readonly ITessageStorage _storage;
      readonly ITypeMap _typeMap;
      readonly TessagingSerializer _serializer;
      readonly AdministrationTeventDispatcher _administrationTevents;
      readonly ITaskRunner _taskRunner;
      readonly CancellationTokenSource _stopping = new();
      readonly IAwaitableThreadShared<RepublisherState> _state = IAwaitableThreadShared.New(new RepublisherState());

      internal FailureNotificationRepublisher(ITessageStorage storage, ITypeMap typeMap, TessagingSerializer serializer, AdministrationTeventDispatcher administrationTevents, ITaskRunner taskRunner)
      {
         _storage = storage;
         _typeMap = typeMap;
         _serializer = serializer;
         _administrationTevents = administrationTevents;
         _taskRunner = taskRunner;
      }

      internal void Start()
      {
         if(!_administrationTevents.HasObservers) return;
         _state.Update(it => it.IsRunning = true);
         _taskRunner.Run(TaskName, RunAsync);
      }

      internal async Task StopAsync()
      {
         await _stopping.CancelAsync().caf();
         await _state.AwaitAsync(it => !it.IsRunning).caf();
      }

      async Task RunAsync()
      {
         try
         {
            await RepublishAllAsync().caf();
         }
         catch(OperationCanceledException) when(_stopping.IsCancellationRequested) {} //The endpoint is stopping.
         finally
         {
            _state.Update(it => it.IsRunning = false);
         }
      }

      //Reads the failed tessages in the same order as the administration's pages.
      async Task RepublishAllAsync()
      {
         var cursor = FailedTessagesCursor.First;
         while(true)
         {
            var page = await _storage.GetFailedTessagesAsync(FailedTessagesQuery.Page(cursor, PageSize), _stopping.Token).caf();
            foreach(var failed in page)
            {
               _stopping.Token.ThrowIfCancellationRequested();
               await RepublishAsync(failed).caf();
            }

            if(page.Count < PageSize) return;
            cursor = FailedTessagesCursor.StartAfter(page[^1]);
         }
      }

      async Task RepublishAsync(ITessagingSqlLayer.FailedTessage failed) =>
         await _administrationTevents.RepublishTessageMarkedFailedAsync(
            FailingTessage.FromFailedTessage(failed, TryDeserialize(failed)),
            failed.MarkedFailedUtc,
            new HandlingFailure(failed.ExceptionType, failed.ExceptionMessage, failed.ExceptionStackTrace),
            _stopping.Token).caf();

      ITessage? TryDeserialize(ITessagingSqlLayer.FailedTessage failed)
      {
         if(failed.Type.IsRemoved)
         {
            this.Log().Warning($"The notification that tessage {failed.TessageId} was marked failed is republished without the tessage itself, because its type {failed.Type.RemovedType.Name} no longer exists in this endpoint's code, or is no longer mapped.");
            return null;
         }

         try
         {
            return failed.DeserializeApplicationTessage(_typeMap, _serializer);
         }
#pragma warning disable CA1031 //This is one tessage of many. Whatever its deserialization throws is logged, its failure is republished untyped, and the loop continues with the next tessage.
         catch(Exception deserializationFailure)
#pragma warning restore CA1031
         {
            this.Log().Warning(deserializationFailure, $"The notification that tessage {failed.TessageId} was marked failed is republished without the tessage itself, because its body could not be deserialized.");
            return null;
         }
      }

      public void Dispose() => _stopping.Dispose();

      class RepublisherState
      {
         internal bool IsRunning;
      }
   }
}
