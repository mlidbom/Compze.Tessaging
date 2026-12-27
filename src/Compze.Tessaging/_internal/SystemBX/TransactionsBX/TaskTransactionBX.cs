using System.Transactions;

namespace Compze.Tessaging._internal.SystemBX.TransactionsBX;

static class TaskTransactionBX
{
   extension(Task)
   {
      internal static Task RunOutsideTransactionScopeAsync(Func<Task> work) => Task.Run(() =>
      {
         LeaveInheritedTransactionScope();
         return work();
      }, CancellationToken.None);

      internal static Task<TResult> RunOutsideTransactionScopeAsync<TResult>(Func<Task<TResult>> work) => Task.Run(() =>
      {
         LeaveInheritedTransactionScope();
         return work();
      }, CancellationToken.None);
   }

   static void LeaveInheritedTransactionScope() => Transaction.Current = null;
}
