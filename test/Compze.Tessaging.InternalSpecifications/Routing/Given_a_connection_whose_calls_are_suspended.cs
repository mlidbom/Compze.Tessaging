using Compze.Must;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia;
using Compze.xUnitBDD;

namespace Compze.Tessaging.InternalSpecifications.Routing;

public class Given_a_connection_whose_calls_are_suspended
{
   const long LastQueryNumber = 5;
   readonly EndpointConnection _connection = new(new EndpointAddress(new Uri("compze.pipe://localhost/Suspended")), new EndpointInformation("Suspended", EndpointId.New(), [], new SubscriptionNotificationSupport(Guid.CreateVersion7(), [])));

   public Given_a_connection_whose_calls_are_suspended() => _connection.SuspendCalls(LastQueryNumber, PeerExchangeFailedException.FromUnreachablePeer("The process could not be reached.", new IOException()));

   [XF] public void it_is_not_open_for_calls() => _connection.IsOpenForCalls.Must().BeFalse();

   [XF] public void the_result_of_a_query_started_before_the_suspension_does_not_resume_them()
   {
      _connection.ResumeCalls(LastQueryNumber);
      _connection.IsOpenForCalls.Must().BeFalse();
   }

   [XF] public void the_result_of_a_query_started_since_the_suspension_resumes_them()
   {
      _connection.ResumeCalls(LastQueryNumber + 1);
      _connection.IsOpenForCalls.Must().BeTrue();
   }

   [XF] public void no_query_result_resumes_them_once_the_process_has_rejected_a_call_because_it_is_stopping()
   {
      _connection.CloseForCalls(new PeerExchangeFailedException(new EndpointStoppingBeforeExecutionException("The endpoint is stopping.")));
      _connection.ResumeCalls(LastQueryNumber + 1);
      _connection.IsOpenForCalls.Must().BeFalse();
   }
}
