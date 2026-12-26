# When two instances of an endpoint discover each other

Each start of an endpoint creates a new *instance* of it. A best-effort endpoint has no process lock, so a new instance
can start while an old one is still running, as in a handover to a new process. **When the two discover each other, the
older one stops with an exception that names the newer one and its address, and the newer one continues to run.** The
registry, and therefore every peer, then lists only the newer one.

| Concept | In the code |
|---|---|
| An endpoint instance, and which of two is newer | [_private/EndpointInstance.cs](../Endpoints/_private/EndpointInstance.cs) |
| What an endpoint does when it discovers another instance of itself | `TessagingRouter.HandleInstanceConflict` in [Routing/TessagingRouter.cs](../_private/Routing/TessagingRouter.cs) |
| Announcing the address again, but never after it has been retracted | [_private/EndpointAddressAnnouncement.cs](../Endpoints/Discovery/_private/EndpointAddressAnnouncement.cs) |
| The exception with which the older instance stops | [Routing/EndpointInstanceSupersededException.cs](../_private/Routing/EndpointInstanceSupersededException.cs) |
| The specifications | `test/Compze.Tessaging.IntegrationSpecifications/EndpointLifecycle/BestEffortEndpointInstances`, and `SameMachine.When_a_newer_instance_of_a_best_effort_endpoint_starts_in_another_process_while_the_older_instance_runs`, which uses several processes |

## Discovering another instance

An instance discovers another one when its router queries an address that the registry lists, and the endpoint there
responds with the same `Endpoints.EndpointId`. Another instance of the same endpoint is never a peer: the router doesn't
connect to it, and doesn't record it in the peer registry. What happens depends on what was discovered:

- **The same instance:** the endpoint connected to itself, because the address that it announced isn't the one on which
  its transport server listens. This is a bug, and an assertion fails.
- **An instance of an exactly-once endpoint:** an assertion fails too. See [exactly-once
  endpoints](#exactly-once-endpoints).
- **A newer instance:** this instance stops with a `Routing.EndpointInstanceSupersededException`. If this instance is
  still starting, its start throws the exception. Later, the exception is a fatal failure, and `IEndpoint.Stopped`
  faults with it.
- **An older instance:** this instance announces its own address again, and continues to run.

`EndpointInstance.IsNewerThan` determines which instance is newer. An instance's id is a version-7 GUID, which begins
with the time when it was created. The ids are compared byte by byte: first the creation time, and within the same
millisecond, the rest of the id. This is a total order, and both instances apply it to the same two ids. So of two
instances that discover each other, exactly one stops.

## Why the newer instance announces itself again

Both registries that Compze ships list only one address for an endpoint: an announcement replaces the previous address
of the endpoint (`InterprocessEndpointRegistry.AnnounceEndpointAddress`,
`NamedRegistry.ReplaceParticipantAnnouncements`). The router ignores its own address. So the instance that the registry
lists can't discover the other one. Only the instance that the registry no longer lists discovers the other. Which
instance that is depends on the order in which they announced themselves, not on the order in which they started:

- **In a handover,** the older instance is running, and the newer one starts and announces itself. This replaces the
  older one's address. The older instance discovers the newer one, and stops.
- **Across machines,** an `AcrossMachines.NetworkEndpointRegistry` lists what the registry server last reported. The
  newer instance queries the registered addresses for the first time immediately after it has announced itself, before
  the server has replaced the older instance's address. So the newer instance also discovers the older one. It announces
  itself again and continues to run. The older one stops when it discovers the newer one.
- **When two instances start at the same time, and the older one announces itself last,** the registry lists the older
  one, and only the newer one can discover the other. If the newer one only continued to run, both would run. No peer
  would send to the newer one, because it isn't listed. And subscribers, which use the same order for a publisher's
  instances, would drop the older one's best-effort tevents for as long as both run. Because the newer one announces
  itself again, the registry lists it, and the older one discovers it and stops.

With a registry that lists every announced address, the second announcement isn't needed: both instances discover each
other, and make the same decision. There, the second announcement has no effect.

**An address is never announced again after it has been retracted.** The router announces the address again during a
reconciliation pass, and such a pass can run while the endpoint stops: a stop retracts the address in an early phase,
and ends the reconciliation a few phases later. `_private.EndpointAddressAnnouncement` therefore uses one lock for
retracting and for announcing again, and announces again only while the address is announced. So an endpoint that stops
is never listed again.

## When exactly one instance stops

When two instances discover each other, exactly one of them stops, because both use the same order. If there are three
or more, only the newest continues to run, because each of the others discovers a newer one. This requires two things:

- **The newer instance announces itself.** An endpoint can be declared to discover others without announcing itself, for
  example because it only publishes. Then its newer instance is never listed, and the older one never discovers it. If
  the newer one discovers the older one, it has no announcement to repeat. So both run. Subscribers then handle the
  best-effort tevents of the newer instance after those of the older one.
  `SameMachine.When_a_publisher_hands_over_from_one_process_to_another_while_the_subscriber_handles_a_tevent_of_the_old_process`
  runs two such instances at the same time.
- **The older instance discovers others.** An instance that only announces itself discovers no other. It continues to
  run, unlisted, after the newer one has announced itself.

## The clocks

The order of two instances is the order of the creation times in their ids. Each time is from the clock of the machine
on which the instance was created. It is the actual order of the starts, unless one of these is the case:

- The two instances run on different machines, and their clocks differ by more than the time between the two starts.
- The clock of a machine was set back by more than that time between the two starts.

Then the instance that actually started last is the one that stops. This isn't silent: its exception contains the other
instance and both start times, each from the clock of its own machine. No tevent is handled out of order, because
subscribers use the same order for a publisher's instances (see [best-effort delivery across a publisher's
instances](best-effort-delivery-across-a-publishers-instances.md)). So the instance that continues to run is also the
one whose tevents they accept. To resolve it, start the new instance again.

## Exactly-once endpoints

An exactly-once endpoint runs in one process at a time. Its process lock in the domain database rejects a second
instance in the listening phase, before that instance announces or discovers anything, with an
`Exceptions.EndpointAlreadyRunningInAnotherProcessException`
(`Discovery.Given_two_hosts_each_starting_an_endpoint_with_the_same_name_and_id`). If the endpoint declares
`ExactlyOnceEndpointBuilder.EnableProcessHandover`, the new instance waits until the old one has stopped and handed the
endpoint over, so the two never run at the same time either. See [the process lock](storage.md#the-process-lock).

Two instances can discover each other only if they store their state in different domain databases. This is a wrong
configuration, in which neither instance is the endpoint's one correct instance. The instance that discovers the other
one stops.

## Two instances in one process

`IEndpointAddressAnnouncer.RetractEndpointAddress` takes both the `Endpoints.EndpointId` and the
`Discovery.EndpointAddress` of the instance that stops, and both registries remove only an entry with this address. So
when an older instance stops in a process that also runs a newer one, the newer one stays listed. If a retraction
contained only the `Endpoints.EndpointId`, it would remove the newer instance's address, and the endpoint would no
longer be listed.

The specifications are
`BestEffortEndpointInstances.When_the_older_instance_stops_after_a_newer_instance_started_in_its_process`, for each
registry, and two for the registries themselves: `and_then_retracts_the_first_address` in
`Given_two_registry_instances_opened_on_the_same_name_and_directory`, and
`and_then_retracts_the_first_address_and_announces_another_endpoint` in
`Given_two_network_registries_opened_on_the_same_name_on_a_registry_server`.
