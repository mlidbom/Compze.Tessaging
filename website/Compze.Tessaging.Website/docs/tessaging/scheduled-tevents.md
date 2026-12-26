# Scheduled tevents

An exactly-once endpoint can schedule a tevent, which it then publishes at a later time. For example, an order can store its
payment deadline and schedule a tevent for that time, in the same unit of work:

```csharp
publisher.PublishAt(new PaymentDeadlineElapsed(order.Id), order.PaymentDeadline);
```

Here, `publisher` is the unit of work's `IUnitOfWorkTeventPublisher`. Pass an `IExactlyOnceTevent` without a publisher wrapper,
and the `DateTimeOffset` when it is due. The order and the schedule commit together, or roll back together. `PublishAtAsync` does
the same, and accepts a cancellation token.

The endpoint stores the schedule in its inbox when the unit of work commits. A waiting schedule uses no handling slot and no
database connection. The tevent is never published before the specified time, but can be published later if the endpoint is busy.
If the endpoint is down, it publishes the tevent when it is started again with the same identity and database.

The endpoint's clock determines when a schedule is due. It is the `TimeProvider` that is registered in the endpoint's container, or
`TimeProvider.System` if none is. In a test, register Microsoft's `FakeTimeProvider`, from the package
Microsoft.Extensions.TimeProvider.Testing, and advance it. When the clock reaches the due time, the publication is due before
`Advance` returns, and the test's own code reads the same time:

```csharp
var clock = new FakeTimeProvider(new DateTimeOffset(2031, 1, 1, 0, 0, 0, TimeSpan.Zero));
endpoint.Registrar.Register(Singleton.For<TimeProvider>().Instance(clock));
//...
clock.Advance(TimeSpan.FromHours(1));
```

When the tevent is due, the endpoint publishes it in a new unit of work, with the ordinary publisher wrapper. The effects of the
participating handlers, the outbox entries for the subscribers that the publisher then knows, and the completion of the schedule
commit together. So a subscriber that was added after the scheduling can receive the tevent, and a known subscriber that is offline
receives it when it returns. The transaction that publishes the tevent determines its place in the order of delivery, so tessages
that were sent while the schedule was waiting can arrive first. See [Delivery guarantees](delivery-guarantees.md).

The tevent is published even if the payment arrived yesterday. So the handler must check whether the order is still waiting for
payment, and change the order only if it is. A taggregate records this change at its current version, by raising a tevent of its
own. A taggregate's versioned tevents can't be scheduled: they must be published immediately.
