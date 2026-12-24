# How endpoints are discovered

An endpoint, or a `Client.TypermediaClient`, has a registry that lists addresses. Discovery asks the process at each address
which endpoint it is, and keeps the connections up to date as processes start, stop and are replaced. Built 2026-12-24, from
the topic [Design: a TypermediaClient finds and waits for its servers as an endpoint does](cloyt:topic?id=09581db9671842e59cb1f7bbb427305e).

| Concept | In the code |
|---|---|
| Discovery: the loop, the questions and which answers are used | [EndpointDiscovery](../_private/Routing/EndpointDiscovery.cs) |
| What discovery tells of the endpoints it finds | [IDiscoveredEndpoints](../_private/Routing/IDiscoveredEndpoints.cs) |
| Connections and the routes of tueries and typermedia tommands, for endpoints and clients | [TypermediaRouter](../_private/Routing/TypermediaRouter.cs) |
| An endpoint's router, which adds delivery | [TessagingRouter](../_private/Routing/TessagingRouter.cs) |
| A client's router | [TypermediaClientRouter](../Typermedia/Client/_private/TypermediaClientRouter.cs) |

- **The guarantee:** the advertisement of an endpoint's later process is never followed by that of an earlier one, and an endpoint
  has one connection at a time. Exactly-once, in-order delivery rests on both, and is
  [walked through below](#exactly-once-in-order-delivery-walked-through).
- **A process that hangs holds up nobody else.** Until 2026-12-24 an endpoint asked one address after another, with no limit on how long the
  answer could take. One process that accepted the connection and never answered kept an endpoint from starting, or from ever
  discovering another endpoint.

## One loop, and a thread for each question

- **One loop reads the registry,** and it alone drops and installs connections, one at a time, awaiting each. So however many
  questions are open, no two connections are ever installed or dropped at the same time.
- **Each question has a thread of its own,** so the loop never waits for a process. A question does nothing but get the
  answer. A process has 15 seconds to answer, on the container's clock, and the question then fails. It fails too if the answer isn't valid: that's the failure
  of the process that gave it, and concerns no other.
- **An answer is valid as a whole or not at all.** It's not when a required part is missing (all but `SubscriptionNotifications` are), a type id can't be read, or it advertises a type that no route can serve
  (`Question.AssertRoutable`). That is judged before the answer is used, so nothing of an invalid one is ever recorded. Were an answer without its
  `HandledTessageTypes` taken for one that handles nothing, every tessage that is still to be delivered to the endpoint would be stranded for good. What fails once
  a valid answer is used, such as recording it, is this endpoint's own failure, and fatal.
- **The loop wakes** when the registry signals a change, when a question is answered, and at the latest after a second. The second
  is for what no signal tells: a process that has crashed, and an address to try again.

Each time it wakes, it makes a pass:

1. It reads the registry.
2. It drops the connections to addresses that are no longer registered.
3. It uses the answers that have arrived, in the order the questions were asked. An answer from an address that isn't registered any
   more is dropped. If the process that answered is already connected, it stays connected where it is.
4. It asks at each registered address that has no connection, whose last question failed, or whose connection requires it: calls over it are
   suspended or closed, or best-effort delivery has met another instance of the endpoint there.

**A process that is listed at two addresses is connected at one of them,** for as long as it can be reached there. A registry can list it
so, such as by its machine's name and by its IP address. The other address has no connection, so it's asked at each pass. When a call or a
delivery couldn't reach the process where it is connected (`EndpointConnection.CouldNotReachProcess`), and it answers at the other address, it is
connected there instead, as any other process is. Until 2026-12-24 whichever address had answered last replaced the
connection, at every pass.

**There is at most one open question for each address.** An address isn't asked again until the loop has woken for another reason than an
answer. Otherwise an address whose connection fails at once would be asked without a pause.

### What a start waits for

- **An endpoint's start** completes once each address listed as it began has been tried: its answer has been used, it has
  failed, or the address has left the registry. So a hanging process delays a start by 15 seconds at most. No later pass waits for a question.
- **A client's `Build`** returns at once, and its first calls wait. The handler-availability timeout of a call counts only once
  each address listed as the client was built has been tried, so that a timeout of zero means "call it if it's there, otherwise
  fail at once".
- **A call goes out as soon as one connected endpoint handles it.** So two endpoints that both handle a type are noticed only once both
  are connected, and `Client.MultipleHandlersForTypermediaTypeException` is thrown only from then on.

### What differs between an endpoint and a client

- **A registry of the application's own may throw** when the token of its wait is cancelled, which happens at each answer. An
  `OperationCanceledException` then only wakes the loop. Any other failure is a failed read of the registry, as below.
- **What connecting is.** For an endpoint it's recording the advertisement and starting the streams that deliver. For a client it's
  knowing what the endpoint serves, and where.
- **A registry that can't be read** is a fatal failure of an endpoint, which stops. Whoever hosts it can start it again. Nobody does
  that for a client, so a client goes on with the endpoints it knows, and reads the registry again
  (`_private.RetryingEndpointRegistry`). A call that finds no handler meanwhile fails with the registry's failure as the `InnerException`.

### Threads

- **The loop waits on a thread of its own** (`ThreadingBX.OwnThread`), since it waits almost all the time, and would otherwise hold one of
  the thread pool's few threads for each endpoint in the process.
- **In a client the whole pass runs on that thread:** nothing in it awaits anything that hasn't completed. So a synchronous call finds its
  endpoint while every thread-pool thread is busy.
- **In an endpoint the pass goes on in the thread pool once it has to wait:** for the database, as an exactly-once endpoint records an
  advertisement, or for the send loops of a connection that it drops. The loop awaits that rather than block its own thread on it: blocking
  once stranded the ambient transaction, whose connection then held its locks until the transaction timed out.
- **The loop's thread lives as long as discovery does,** since Windows cancels the I/O that a thread began when that thread ends, such as a
  database command that the pass still awaits.

## Exactly-once, in-order delivery, walked through

### What delivery needs of discovery

A receiver's advertisement decides what is stored for it, and what is stranded: when a new advertisement lacks a type that the
previous one had, the undelivered tessages of that type are stranded for good ([peers](peers.md#the-advertisement-lifecycle)). And
the pair's order rests on one stream at a time sending from a backlog loaded after it registered with the outbox's numbering
([how the outbox numbers each pair's tessages](how-the-outbox-numbers-each-pairs-tessages.md)). So discovery has to give:

1. **An earlier process's advertisement is never recorded after a later one's.** Otherwise what only the later process handles is
   stranded, although it runs and handles it.
2. **An advertisement is recorded before a connection is installed.** Otherwise the new stream loads and delivers tessages that the
   recording is about to strand.
3. **A receiver's old stream has ended before its new one starts.**

### 1. An earlier process's advertisement is never recorded after a later one's

**The rule: an answer is used only if its question was asked after the last use of an answer of the same endpoint.** Otherwise the
address is asked again at once.

The proof. An exactly-once endpoint's processes answer discovery one after another, never two at the same time: a process
listens only while it holds the endpoint's process lock. Say that process P gave the answer used last, and that Q gives the next
answer for the same endpoint that the rule lets through.

- P answered before its answer was used.
- Q was asked after that use, and answered after it was asked.
- So Q answered after P did, and is P itself or a later process. ∎

Questions are numbered, and the rule compares numbers, so no clock is involved. The loop alone asks questions and uses answers,
so "asked after that use" is a number higher than the last one given out when the answer was used.

**Why the order of the questions isn't enough:** a question can wait at an address before anything listens there, as with a registry of
fixed addresses. The endpoint's next process can then answer a question that was asked before the one its old process
answered. The first version of this used answers in the order of their questions, and stranded a tevent in that case.
`ExactlyOnce.When_a_receivers_old_process_answers_discovery_after_its_next_process_has` specifies both orders.

- **The numbers are kept for as long as discovery runs,** also for an endpoint that has no connection any more: its old process's
  answer can arrive after its next process has come and gone.
- **An advertisement never changes while a process runs,** so it doesn't matter how long after the answer it's recorded.
- **An answer from an address that has left the registry isn't used.** The registry is read after the answer arrived, so a process that
  retracted its address before then isn't connected to.
- **A best-effort endpoint has no process lock,** so an old and a new process of it can run at the same time, and the proof doesn't hold for
  it. It has nothing stored to strand. The registry decides which of the two its peers are connected to:
  [when two instances of an endpoint discover each other](when-two-instances-of-an-endpoint-discover-each-other.md).
- **The limit is the process lock's own:** a process that loses its lock while it runs stops itself, and until it has, it and the next one
  can both answer ([the process lock](storage.md#the-process-lock)). That was so before too.

### 2. and 3. The order of an installation

`TessagingRouter.ConnectAsync` does the same as before 2026-12-24, in the same order, and the loop awaits all of it before it does anything
else:

1. **`TessagingConnection.StartInstallation`** counts the installation as work in flight, for the testing host.
2. **`IPeerRegistry.RecordAdvertisementAsync`** strands what the new advertisement lacks, stores it, puts it into effect in
   memory, and resolves what is held for the peer.
3. **`TessagingRouter.DropConnectionAsync`** drops the connection to the process that was at the address, and any other connection to the same
   endpoint. It waits until their send loops have ended.
4. **`TessagingRouter.TryInstall`** publishes the routes and starts the new streams, in one update of the router's monitor.

So a stream starts only after the recording, and after the endpoint's old stream has ended. **The connection to replace is looked up
when the answer is used,** not when the question was asked: other answers may have installed and dropped connections in between.

**What is published while an answer waits to be used** goes by the advertisement in effect until then, as it always has between a process's
start and its discovery. The recording then strands what the new process doesn't handle.

### When another endpoint takes over what one handled

An exactly-once tommand's type has one connected handler at most. A pass drops the connections to unregistered addresses before it
uses any answer, and reads the registry before both. So when a new endpoint has replaced one that is gone, the old one's route is removed
before the new one's is added.

### Calls that couldn't reach a process

When a call can't reach a process, its connection is suspended for calls until that process has answered again. **Only an answer to a question
asked after the suspension resumes it:** an earlier one says nothing about whether the process can be reached since. This concerns
tueries and typermedia tommands alone. The streams don't stop when calls do.

### The windows

- **A crash before the recording has committed:** nothing has changed, or the reconciliation has stranded what the new
  advertisement lacks. The next start asks again, and records again.
- **A crash after the recording, before the new stream starts:** the advertisement is stored. The next start's connection loads
  the backlog.
- **A stop during a pass:** the stop cancels the open questions, and waits for the pass, so for any recording in it, and for the questions'
  threads. Nothing of discovery runs once the endpoint gives up its process lock.
- **A process that answers and then ends before its answer is used:** if its address is still registered, a connection to it is
  installed, as when it had ended just after. Its deliveries fail and are tried again until its next process is discovered.
- **A process that hangs:** its question fails after 15 seconds and is asked again. The connections to all others are kept up to date
  meanwhile. What is stored for the endpoint waits.

## Where it's specified

- **Late answers:** `ExactlyOnce.When_a_receivers_old_process_answers_discovery_after_its_next_process_has`, and
  `UnavailableEndpoints.When_an_endpoint_answers_discovery_only_once_it_is_registered_no_more`.
- **Hanging processes, the 15 seconds, and a start that waits for every address:** `UnavailableEndpoints.When_a_registered_process_hangs`.
- **A process listed at two addresses:** `ExactlyOnce.When_a_receiver_is_listed_at_two_addresses`,
  `UnavailableEndpoints.When_an_endpoint_is_listed_at_two_addresses`, and
  `When_best_effort_delivery_is_interrupted.delivery_goes_on_at_the_subscribers_other_address_once_it_cannot_be_reached_where_it_is_connected`.
- **Invalid answers:** `UnavailableEndpoints.When_a_registered_process_gives_an_invalid_answer`, and
  `ExactlyOnce.When_a_receivers_answer_to_discovery_lacks_what_the_receiver_handles`.
- **An application's own registry:** `Typermedia.Given_an_applications_registry_that_throws_when_its_wait_is_cancelled`.
- **Calls that wait, for both an endpoint and a client:** the facts with `PCTForEachCallerAttribute` in
  `test/Compze.Tessaging.Specifications/Typermedia/UnavailableEndpoints`.
- **Suspended calls:** `Routing.Given_a_connection_whose_calls_are_suspended`, in Compze.Tessaging.InternalSpecifications.
- **A client's registry:** `Typermedia.Given_a_pure_client_whose_registry_cannot_be_read`, and those of a registry that lists no
  endpoint, or an address where nothing listens.
- **With every thread-pool thread held:** `WithEveryThreadPoolThreadHeld.The_navigator_of_a_typermedia_client_calling_another_process`.
