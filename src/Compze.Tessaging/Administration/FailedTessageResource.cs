using Compze.Tessaging.Administration._private;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.Administration;

///<summary>A tessage that an endpoint has marked failed: the endpoint's retry policy gave up on it, or the<br/>
/// endpoint cannot deserialize it. The endpoint does not handle it again until it is retried.</summary>
public class FailedTessageResource
{
   internal FailedTessageResource(ITessagingSqlLayer.FailedTessage failed, EndpointId endpoint)
   {
      //todo: Before the administration bus carries this resource between processes, give it a constructor
      //   that can restore its resource properties without an inbox SQL row.
      Id = failed.TessageId;
      Sender = failed.SenderEndpointId;
      TessageTypeName = failed.Type.Name;
      Body = failed.SerializedTessage;
      FailedHandlingAttempts = failed.FailedHandlingAttempts;
      FailingDuration = failed.FailingDuration;
      MarkedFailedAt = failed.MarkedFailedUtc;
      LastFailure = new HandlingFailure(failed.ExceptionType, failed.ExceptionMessage, failed.ExceptionStackTrace);
      if(failed.CanBeRetried) Retry = new RetryFailedTessageTommand(endpoint, Id);
   }

   ///<summary>The id of the tessage.</summary>
   public TessageId Id { get; }

   ///<summary>The endpoint that sent the tessage. It is the administered endpoint itself for a tessage that the<br/>
   /// endpoint sent itself.</summary>
   public EndpointId Sender { get; }

   ///<summary>The full name of the tessage's type. If the type no longer exists in the endpoint's code, the last<br/>
   /// name it had.</summary>
   public string TessageTypeName { get; }

   ///<summary>The tessage, as serialized by Compze.</summary>
   public string Body { get; }

   ///<summary>How many attempts to handle the tessage have failed, including those before a restart of the<br/>
   /// endpoint or a retry.</summary>
   public int FailedHandlingAttempts { get; }

   ///<summary>How long the handling had been failing when the endpoint's retry policy gave up.</summary>
   public TimeSpan FailingDuration { get; }

   ///<summary>When the tessage was marked failed.</summary>
   public DateTimeOffset MarkedFailedAt { get; }

   ///<summary>What the last handling attempt failed with.</summary>
   public HandlingFailure LastFailure { get; }

   ///<summary>The tommand that retries the tessage. Null if the tessage cannot be retried.</summary>
   ///<remarks>
   /// <para>The endpoint handles a retried tessage as if it had just been received. So its retry policy starts<br/>
   /// again, and it is no longer in its place in the order. If the tessage is not marked failed any more, posting<br/>
   /// the tommand does nothing.</para>
   /// <para>A tessage cannot be retried while its type does not exist in the endpoint's code. A tommand of a<br/>
   /// nontransactional handler can never be retried, since the result of its failure has been committed. Send a<br/>
   /// new tommand instead.</para>
   ///</remarks>
   public IAdministrationTommand? Retry { get; }
}
