using Compze.Internals.Contracts;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine._private;

sealed partial class TeventObservationDispatcher
{
   sealed class UncommittedUnitsOfWork
   {
      readonly Dictionary<UnitOfWorkId, UnitOfWorkBatch> _byUnitOfWork = new();
      readonly List<UnitOfWorkBatch> _pendingCommits = [];

      internal IReadOnlyCollection<UnitOfWorkId> UnitsOfWork => _byUnitOfWork.Keys;

      internal IReadOnlyList<UnitOfWorkBatch> PendingCommits => _pendingCommits;

      internal UnitOfWorkBatch? FindBatch(UnitOfWorkId unitOfWork) => _byUnitOfWork.GetValueOrDefault(unitOfWork);

      internal void Add(UnitOfWorkBatch unitOfWork) => _byUnitOfWork.Add(unitOfWork.UnitOfWork, unitOfWork);

      internal void StartCommit(UnitOfWorkBatch unitOfWork)
      {
         Invariant.Assert(!_pendingCommits.Contains(unitOfWork), () => "A unit of work enqueues pending observations only once per queue.");
         _pendingCommits.Add(unitOfWork);
      }

      internal void EndCommit(UnitOfWorkBatch unitOfWork) => _pendingCommits.Remove(unitOfWork);

      internal void Remove(UnitOfWorkId unitOfWork) => _byUnitOfWork.Remove(unitOfWork);
   }
}
