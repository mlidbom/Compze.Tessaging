using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Administration;

///<summary>A page of the tessages that an endpoint has marked failed, the earliest first.</summary>
///<remarks>A tessage that is retried and fails again while you read the pages can appear twice.</remarks>
public sealed class FailedTessagesPage<TTessage> where TTessage : ITessage
{
   internal FailedTessagesPage(IReadOnlyList<FailedTessageResource<TTessage>> failedTessages, IAdministrationTuery<FailedTessagesPage<TTessage>>? next)
   {
      FailedTessages = failedTessages;
      Next = next;
   }

   ///<summary>The tessages on the page.</summary>
   public IReadOnlyList<FailedTessageResource<TTessage>> FailedTessages { get; }

   ///<summary>Gets the next page. Null on the last page.</summary>
   public IAdministrationTuery<FailedTessagesPage<TTessage>>? Next { get; }
}
