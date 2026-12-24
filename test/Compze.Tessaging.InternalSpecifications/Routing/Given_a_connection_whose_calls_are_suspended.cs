using Compze.Must;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia;
using Compze.xUnitBDD;

namespace Compze.Tessaging.InternalSpecifications.Routing;

///<summary>A call couldn't reach an endpoint's process, after discovery had asked its fifth question. An internal specification because a consumer can't have a question<br/>
/// asked before the call fails and answered after it: whether the answer resumes the calls then shows only in one more call that fails and is sent again.</summary>
public class Given_a_connection_whose_calls_are_suspended
{
   const long LastQuestion = 5;
   readonly EndpointConnection _connection = new(new EndpointAddress(new Uri("compze.pipe://localhost/Suspended")), new EndpointInformation("Suspended", EndpointId.New(), [], new SubscriptionNotificationSupport(Guid.CreateVersion7(), [])));

   public Given_a_connection_whose_calls_are_suspended() => _connection.SuspendCalls(LastQuestion, PeerExchangeFailedException.FromUnreachablePeer("The process could not be reached.", new IOException()));

   [XF] public void it_is_not_open_for_calls() => _connection.IsOpenForCalls.Must().BeFalse();

   [XF] public void the_answer_to_a_question_asked_before_the_suspension_does_not_resume_them()
   {
      _connection.ResumeCalls(LastQuestion);
      _connection.IsOpenForCalls.Must().BeFalse();
   }

   [XF] public void the_answer_to_a_question_asked_since_the_suspension_resumes_them()
   {
      _connection.ResumeCalls(LastQuestion + 1);
      _connection.IsOpenForCalls.Must().BeTrue();
   }

   [XF] public void no_answer_resumes_them_once_the_process_has_rejected_a_call_because_it_is_stopping()
   {
      _connection.CloseForCalls(new PeerExchangeFailedException(new EndpointStoppingBeforeExecutionException("The endpoint is stopping.")));
      _connection.ResumeCalls(LastQuestion + 1);
      _connection.IsOpenForCalls.Must().BeFalse();
   }
}
