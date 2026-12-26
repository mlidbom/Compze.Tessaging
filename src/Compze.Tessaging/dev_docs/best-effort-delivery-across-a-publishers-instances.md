# Best-effort delivery across a publisher's instances

**A subscriber handles a publisher's best-effort tevents in the order in which they were published, also across the
publisher's instances.** Each start of a publisher creates a new instance of it, such as when it restarts or hands over
to a new process. The subscriber finishes with the old instance before it runs its notification handlers for the new
instance, and before it handles the new instance's tevents. It has finished with the old instance when it has handled
the one tevent that the old instance may still be delivering, when the old instance's connection has closed, or when ten
seconds have passed. It drops everything that the old instance delivers after that. Best-effort delivery allows this
loss.

| Concept | In the code |
|---|---|
| The delivering instance of each publisher, and the handover | `BestEffortDelivery.DeliveringPublisherInstances` |
| Which of two instances is newer | `EndpointInstance.IsNewerThan` |
| When a client instance has no connection any more | `Transport.IClientInstancePresence`, implemented by `FramedConnections.ServerPeer` |
| The publisher instance that a request with a best-effort tevent contains | `TransportRequest.Publisher` |
| The specifications | `test/Compze.Tessaging.Specifications/BestEffort/Handover`, and `SameMachine.When_a_publisher_hands_over_from_one_process_to_another_while_the_subscriber_handles_a_tevent_of_the_old_process`, which uses several processes |

## The design: each publisher's delivering instance

A publisher instance sends a subscriber two things: its best-effort tevents, and *start notices*. A start notice
(`BestEffortDelivery.DeliveryStartedOrResumedNotice`) says that delivery to the subscriber has started, or has resumed
after tevents may have been lost. The subscriber then runs its *notification handlers*, which it registered with
`IBestEffortSubscriptionNotifications.OnDeliveryStartedOrResumedFrom`.

The subscriber stores, for each publishing endpoint, which instance is its **delivering instance**. This is the only
instance whose best-effort tevents and start notices the subscriber accepts. In a **handover**, a newer instance becomes
the delivering instance. During the handover, the replaced instance is the **previous instance**. The subscriber
finishes with it before it handles anything from the new one.

One lock protects the whole state of all publishers, and every decision below is made while it is held.

**Which instance is newer.** The id of an instance is a version-7 GUID. Its first 48 bits are the time when the instance
started, in milliseconds. The instance that started later is newer. If two started in the same millisecond, the rest of
the id decides, so every subscriber comes to the same result. The order in which instances contact a subscriber has no
effect: an old instance that contacts it for the first time after the new one did is still the older one.

**When a tevent or a start notice arrives from instance X of publisher E,** what happens depends on X:

1. **X is the delivering instance.** A tevent waits until the subscriber has finished with any previous instance, and no
   other tevent from E is being handled. Then it is handled. A start notice is acknowledged immediately. Its
   notification handlers run when the subscriber has finished with any previous instance.
2. **X is newer than the delivering instance, or E has no delivering instance.** X becomes the delivering instance, and
   the one that it replaces becomes the previous instance. If a handover is already in progress, the previous instance
   stays the same, and the instance that X replaces never delivers. Then the subscriber continues as in 1.
3. **X is the previous instance.** The subscriber handles one tevent from it: the one that may have been on its way. It
   has then finished with X, and drops everything else from it.
4. **X is older than the delivering instance.** Everything from it is dropped: a tevent is acknowledged and not handled,
   and a start notice is acknowledged and ignored. There is one exception: if the delivering instance has no connection
   any more, and none of its tevents is being handled, X becomes the delivering instance again, as in 2. The subscriber
   then runs its notification handlers without a start notice, because X doesn't send a new one. This happens when a new
   instance crashes while the old one continues to run.

**The subscriber has finished with the previous instance** when none of its tevents is being handled, and one of these
is true:

- A tevent from it that was being handled when the handover began, or that arrived during the handover, has been
  handled.
- It has no connection any more.
- The time limit has passed.

The subscriber always waits for a handler that is running, because it can't undo what the handler does.

**The time limit is ten seconds,** the same time after which the TCP transport detects that a machine has vanished
(`Transport.VanishedMachineDetection`). It applies only if the old instance stays connected and delivers nothing,
because it hangs, or because it runs at the same time as the new one. The subscriber can't distinguish an old instance
that has nothing to deliver from one whose tevent is still on its way. So such a handover takes the whole ten seconds.

**After each handover, the subscriber runs the notification handlers for E.** The start notice from the new instance
causes this or, in case 4, the subscriber itself.

**When the subscriber stops, every wait ends.** Tevents that wait are dropped, and the notification handlers of start
notices that wait don't run. This is a separate phase of the stop. It comes before the phases that stop the notification
handlers and wait for the admitted requests. So a stop never has to wait for the time limit.

## Why the order is always preserved

For one subscriber and one publishing endpoint E:

- **Two tevents from E are never handled at the same time.** A tevent from the delivering instance is handled only when
  the subscriber has finished with any previous instance, and no other tevent from E is being handled. The one tevent
  from the previous instance can't overlap with these, because the subscriber has finished with the previous instance
  only when none of its tevents is being handled.
- **The tevents of one instance are handled in the order they were published.** The publisher has one queue for the
  subscriber, and one tevent in flight at a time. The subscriber acknowledges a tevent after its handlers have run. A
  tevent that is lost on the way is lost as best-effort delivery allows.
- **No older tevent is handled after a newer instance's.** When a tevent or the notification handlers of a newer
  instance have started, the older instance is neither the delivering nor the previous instance. So everything that it
  still delivers is dropped, by rule 4. This changes only if the newer instance has no connection any more, and none of
  its tevents is being handled. Making the older instance the delivering one is then a new handover, after which the
  notification handlers run.
- **The notification handlers run after the old instance's last tevent.** They run for the new instance only when the
  subscriber has finished with the previous one. So if a notification handler reads the publisher's state, it does so
  after the last handled tevent from the old instance, and no tevent from the old instance is handled afterwards.
- **Time never determines the order.** The time limit determines only how many of the old instance's tevents are lost,
  and never the order in which tevents are handled.

The order isn't defined between a tevent and what a notification handler reads, within one instance: a tevent can arrive
before or after the read, because they travel separately. But the read never comes before a tevent from an older
instance.

**The order depends on the clocks of the machines.** If two instances of an endpoint start on two machines whose clocks
differ by more than the time between the two starts, the subscriber's order of the two is wrong. It then drops the
tevents of the newer instance as long as the older one is connected. When the older one's connection closes, it accepts
the newer one again, and runs its notification handlers. No tevent is handled that is older than what these handlers
read. So the order is preserved, and only more tevents are lost. If the two instances also discover each other through a
registry, the one that is older in this order stops: see [when two instances of an endpoint discover each
other](when-two-instances-of-an-endpoint-discover-each-other.md).

## Why exactly-once delivery isn't affected

- **Exactly-once tessages don't use the delivering instance.** The inbox admits them according to their
  `Transport.DeliveryStreamPosition`, in the order of the delivery stream.
- **The transport server provides only one additional signal:** a task that completes when a client instance has no
  connection any more. The server already counts these connections. Its limit on running requests, its reader slot and
  its limit of one best-effort tevent at a time for each client instance work independently of this.
- **A tevent that waits blocks nothing that exactly-once delivery needs.** It uses one of the 64 requests that the new
  publisher instance can have outstanding at the subscriber (`ExchangeFraming.Window`), for at most ten seconds and the
  duration of one handler of the old instance. Exactly-once delivery has one request in flight for each pair of
  endpoints, and needs only one.
- **A start notice that waits blocks nothing.** It is acknowledged immediately, and only the start of its handlers
  waits. No order is defined between best-effort and exactly-once delivery.
