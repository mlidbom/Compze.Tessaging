# Tommand execution policies

A `TommandExecutionPolicy<TTommand>` controls all handling attempts of one registered
[nontransactional tommand handler](nontransactional-tommand-handlers.md).

| Property | Behavior |
|---|---|
| `MaximumConcurrentHandlingAttempts` | Limits the concurrent handling attempts of this registration. Other registrations aren't affected. |
| `HandlingAttemptTimeout` | Requests cancellation after this time. A handler that ignores this counts toward the limit until it returns, and a result that it then returns is discarded. |
| `RetryPolicy` | Decides after each recorded failure whether to retry, and after what delay. The decision and the time of the next attempt survive a restart. |
| `OnGivingUp` | Creates the final result when the policy gives up. It gets the tommand and an `IGivingUpContext`, with the `Failure` of the last attempt and the endpoint's `TimeProvider`. The tessages in the result commit together with the failed mark. Without `OnGivingUp`, the result is empty. |

`RetryPolicy.GiveUpAfter(duration)` uses the inbox's increasing delays, and gives up when the tommand has been failing for that
time. Implement `IRetryPolicy<TTommand>.Decide` if the decision depends on the tommand, on the number of failed handling attempts,
on how long it has been failing, or on whether the attempt timed out. Return `ITommandRetryDecision.RetryAfter(delay)` or
`ITommandRetryDecision.GiveUp`. During the delay, the tommand stays in its receiver's inbox, and doesn't count toward the
registration's limit.

If the endpoint can't deserialize a tommand, the tommand is marked failed at its first handling attempt, with an empty result. A
retry can't fix this, and neither the policy nor `OnGivingUp` can be called, because both take the tommand. With
`RetryPolicy.RetryForever`, the tommand is retried with increasing delays, until a deployment of the endpoint can read it.

The policy and `OnGivingUp` run outside any transaction. They must be repeatable and have no side effects, because the endpoint may
call them again if it crashes before it has committed the decision. If a stop of the endpoint interrupts a handling attempt, this
changes neither the number of failed attempts nor the time left for retries. The next process starts a new attempt, with the full
timeout.

An at-least-once tommand that has been marked failed is still listed in the endpoint's administration, but its `Retry` is null. To
resume the operation, record the decision in the domain, and send a new tommand with a new id. See
[Administering endpoints](administration.md).
