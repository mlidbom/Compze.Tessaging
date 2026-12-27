# TCP and discovery across machines: what is left

The TCP transport and the registry across machines are built and released, and were tested between two machines in [the
across-machines lab](../../../../dev_docs/across-machines-lab.md). The API is `TcpEndpointTransport(listenAddress)` in
Compze.Tessaging, and `EndpointRegistryServer` and `NetworkEndpointRegistry` in Compze.Hosting. This document lists what is not
built or not decided.

## Security

**Security waits** (Magnus, 2026-12-22), because Compze is alpha, and runs only on his own machines, behind a router that blocks
all access from the internet.

- **Neither the TCP transport nor the registry server authenticates or encrypts.** Anyone who can connect can call every handler,
  and announce any address in any registry. So use them only on an isolated network, and listen on one address only.
- **What is missing for production:**
  - authentication and authorization of peers
  - encryption, and protection against changed data
  - a registry that only trusted parties can write to
  - a limit for how much a peer can send. A frame can declare a length of up to 2 GB, and the server buffers what arrives of it
    (`ExchangeFraming`). `RegistryConnection` allocates whatever a length field says. Magnus deferred this on 2026-12-02: "We'll
    look at this when we get around to looking at security."
- **The estimate:** encryption and certificates for both ends are an `SslStream` around the connection, about 100 to 200 lines.
  The larger part of the work is to distribute and renew the certificates.
- **Authorization by type of tessage belongs above the transport,** where it applies to every transport. Every server dispatches
  through `TransportRequestHandlerMap`, and every client sends through `IEndpointTransportClient`. Tracing and metrics would
  belong there too. [The administration bus](tessaging-administration-bus.md) also needs this.

## Addresses and ports

- **How does an application find the address to listen on?** `TcpEndpointTransport` takes an `IPAddress`. How an application finds
  its machine's address on the shared network is not decided: a literal address, a subnet to match, or the name of a network
  adapter.
- **Fixed ports?** Today, the operating system chooses a free port at each start, so a firewall needs a rule for each program.
  With fixed ports, it could have a rule for each port. An endpoint could then also be deployed at a configured address, as
  [Tessaging](../tessaging.md#lifecycle-and-topology) describes.
  - **A fixed port isn't always available.** Hyper-V reserves ranges of ports each time its host starts, and other ranges each
    time. In December 2026, port 50505 was in one of them on threadripper after a restart.

## Specifications

- **The end of a process that participates in a registry across machines** is specified only by disposing its registry in the same
  process. The real case has been tested only in the lab.
- **Should the lab become specifications?** They could run only where the lab machine exists, so neither in `C-Test` nor in CI,
  like Deskmancer's Hyper-V matrix. Today, a person or an aigent reads the lab's output, and nothing asserts it.

## Use by Deskmancer

The transport and the registry were built for Deskmancer, which doesn't use them yet (checked 2026-12-26). It wants to run its
specifications in a process on a Hyper-V host, against endpoints in a guest.

- **It needs two separate registries,** one for each of its channels: the observation channel, and the channel of the real-Windows
  driver. Two registry names on one registry server provide this. The process with the specifications can host the server.
- **What is left** is an environment for the two channels, which uses a `NetworkEndpointRegistry` and the TCP transport, and a way
  to give the server's address to the processes in the guest. On the switch `Lab NAT`, the host's address is the same on every
  host, also after a restart. How Deskmancer's own Hyper-V runs will assign addresses is not known.
- **Its specifications must declare a longer handler-availability timeout.** The default of 30 seconds is probably shorter than a
  sign-in in the guest.

## Smaller questions

- **The suppression of CA2000 (dispose objects before losing scope) in `TcpConnectionOpener`:** the analyzer can't follow the
  socket's ownership into the `NetworkStream` that closes it. The alternative is the analyzer option
  `dispose_ownership_transfer_at_constructor` for the whole repository.

## An idea, not proposed

Two endpoints could use one connection for both directions, so that only one of them must accept connections. A delivery stream
could also send ahead, instead of waiting for the acknowledgement of each exchange. Both need another interface than today's
transports have, which handles one request and one response at a time.
