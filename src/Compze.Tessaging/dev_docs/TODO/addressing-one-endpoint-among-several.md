# Addressing one of several endpoints with a TessageBus tommand: not designed

For typermedia, this is built. A tuery or typermedia tommand contains the endpoint that it goes to, by implementing
`IEndpointAddressedTypermediaTessage`. The published page [An API that several endpoints
serve](https://compze.net/docs/typermedia/endpoint-addressed-tessages.html) describes it.

For tommands that are sent on the TessageBus, it isn't designed. Build it when a consumer needs it.

## Decided by Magnus, 2026-12-21

- **The tessage contains its endpoint, and the caller never names one.** Typermedia is hypermedia: a caller follows the links and
  forms of a resource, and a link knows where it leads. An earlier idea was a navigator for one endpoint,
  `navigator.At(endpointId)`. Every caller would then have had to know where to send each call, and one navigation couldn't have
  led from one endpoint to another. Magnus: "Absolutely 100% wrong."
- **The value never changes for an existing tessage.** The code that creates the tessage sets it. Compze never sets or changes it,
  not even from the endpoint that responded. Magnus: "Absolutely not."

## What is missing

- **A sender can't choose between several endpoints that handle a tommand's type.** A tommand on the TessageBus is bound to one
  receiver: the connected endpoint that handles it, or otherwise the only known one
  (`IHandlerAvailability.AwaitBindableReceiverAsync`). If several are known and none is connected, the send fails with a
  `MultipleHandlersForTessageTypeException` when its timeout expires.
- **`IEndpointAddressedTypermediaTessage` can't be used for it.** A tommand on the TessageBus must be sent in a transaction, and a
  typermedia tessage never is, so the rules for tessage types reject the combination.
- **Discovery returns only the identity of an endpoint and the types that it handles.** `EndpointInformation` contains nothing that the application
  chooses, such as which workspace an instance has open. Typermedia doesn't need it: an endpoint that knows the instances returns
  resources that lead to them.
- **Known peers accumulate.** If an instance creates a new `EndpointId` at each start, every exactly-once endpoint that discovers
  it stores another known peer. See [Peers](../peers.md).
