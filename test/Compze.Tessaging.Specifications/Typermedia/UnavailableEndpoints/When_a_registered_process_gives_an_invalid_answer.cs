using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Specifications.FramedConnections;
using Compze.Tessaging.Typermedia.Client;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract class When_a_registered_process_gives_an_invalid_answer : CallerSpecification
{
   const string Id = """ "Id":"5d0c2a7e-93b1-4f68-8a4d-e7b6015c3f92" """;
   const string NoTypes = """ "HandledTessageTypes":[] """;
   const string RandomInstance = """ "SubscriptionNotifications":{"InstanceId":"6b1f0c3d-2a5e-4f78-9c41-8d7e5b2a0f96","PublishersOfInterest":[]} """;
   const string Instance = """ "SubscriptionNotifications":{"InstanceId":"01941f29-7c00-7b3a-9d5e-2f8c6a1b4e70","PublishersOfInterest":[]} """;

   readonly TestServerPeer _process = TestServerPeer.CreateForCurrentTransport();
   readonly string _reply;
   readonly CancellationTokenSource _stopping = new();
   Task _respondTask = Task.CompletedTask;
   int _sentReplyCount;

   private protected When_a_registered_process_gives_an_invalid_answer(string reply) => _reply = reply;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _respondTask = RespondToQueriesAsync();
      Discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _process.Address);
      await ReconcileUntilProcessRespondsAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await base.DisposeAsyncInternal();
      await _stopping.CancelAsync();
      await _respondTask;
      await _process.DisposeAsync();
      _stopping.Dispose();
   }

   async Task RespondToQueriesAsync()
   {
      try
      {
         await _process.AcceptExchangesAsync(window: 2, _stopping.Token);
         while(true)
         {
            var queryId = await _process.ReadRequestIdAsync(_stopping.Token);
            await _process.WriteFrameAsync(2, FramedConnectionWire.Success, queryId, writer =>
            {
               writer.Write((ushort)0);
               FramedConnectionWire.WriteString(writer, _reply);
            }, _stopping.Token);
            Interlocked.Increment(ref _sentReplyCount);
         }
      }
      catch(Exception exception) when(exception is OperationCanceledException or IOException) {} //Expected when the fact has ended and the Caller has closed its connection.
   }

   Task ReconcileUntilProcessRespondsAsync()
   {
      var previousReplyCount = Volatile.Read(ref _sentReplyCount);
      return ReconcileUntilAsync(() => Volatile.Read(ref _sentReplyCount) > previousReplyCount);
   }

   async Task AssertRecordedAsProcessFailureAsync()
   {
      using var timeout = new CancellationTokenSource(WaitTimeout);
      while(true)
      {
         timeout.Token.ThrowIfCancellationRequested();
         var call = Navigator.GetAsync(new NumberTuery());
         await AdvanceToEndOfTimeoutAsync(call, remaining: HandlerTimeout);
         var failure = await GetFailureAsync<NoHandlerForTypermediaTypeException>(call);
         if(!failure.FailedConnections.TryGetValue(_process.Address, out var reason)) continue; //The Caller hasn't read the response yet.
         if(reason is TimeoutException) //The Caller hadn't read the response either when its clock was advanced past the time that the process has to respond.
         {
            await ReconcileUntilProcessRespondsAsync();
            continue;
         }

         reason.Must().BeAssignableTo<InvalidDataException>();
         return;
      }
   }

   public class without_the_endpoints_id() : When_a_registered_process_gives_an_invalid_answer($$"""{"Name":"Process",{{NoTypes}},{{Instance}}}""")
   {
      [PCTForEachCaller] public Task a_call_that_finds_no_handler_says_so() => AssertRecordedAsProcessFailureAsync();

      [PCTForEachCaller] public async Task the_caller_still_finds_and_calls_an_endpoint_that_starts_afterwards()
      {
         var server = await StartServerInstanceAsync();
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, server.Endpoint.Address!);
         var call = Navigator.GetAsync(new NumberTuery());
         await ReconcileUntilCompletedAsync(call);
         (await call).Value.Must().Be(1);
      }
   }

   public class without_what_the_endpoint_handles() : When_a_registered_process_gives_an_invalid_answer($$"""{"Name":"Process",{{Id}},{{Instance}}}""")
   {
      [PCTForEachCaller] public Task a_call_that_finds_no_handler_says_so() => AssertRecordedAsProcessFailureAsync();
   }

   public class without_the_endpoints_instance() : When_a_registered_process_gives_an_invalid_answer($$"""{"Name":"Process",{{Id}},{{NoTypes}}}""")
   {
      [PCTForEachCaller] public Task a_call_that_finds_no_handler_says_so() => AssertRecordedAsProcessFailureAsync();
   }

   public class with_an_instance_id_that_is_not_a_version_7_GUID()
      : When_a_registered_process_gives_an_invalid_answer($$"""{"Name":"Process",{{Id}},{{NoTypes}},{{RandomInstance}}}""")
   {
      [PCTForEachCaller] public Task a_call_that_finds_no_handler_says_so() => AssertRecordedAsProcessFailureAsync();
   }

   public class with_a_type_id_that_cannot_be_read() : When_a_registered_process_gives_an_invalid_answer($$"""{"Name":"Process",{{Id}},{{Instance}},"HandledTessageTypes":["not a type id"]}""")
   {
      [PCTForEachCaller] public Task a_call_that_finds_no_handler_says_so() => AssertRecordedAsProcessFailureAsync();
   }

   public class that_is_no_JSON() : When_a_registered_process_gives_an_invalid_answer("an answer")
   {
      [PCTForEachCaller] public Task a_call_that_finds_no_handler_says_so() => AssertRecordedAsProcessFailureAsync();
   }
}
