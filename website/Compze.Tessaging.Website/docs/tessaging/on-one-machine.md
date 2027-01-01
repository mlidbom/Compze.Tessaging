# Processes on one machine

An application can consist of several processes on one machine, such as a desktop application, a background indexer and a tray
helper. Each process hosts endpoints, which communicate with those of the other processes. You need no web server, no database
server, and no configuration of ports or addresses. Each process declares its endpoints, and opens the registry that the
application's processes share.

## Named pipes, and an address for each start

The named-pipe transport is part of Compze.Tessaging. It uses .NET's own pipes, so a process loads no web framework for it. To use
it, call `NamedPipeEndpointTransport()` in the endpoint's environment.

- **An endpoint gets a new address each time it starts.** You never configure or store addresses. An endpoint is identified by its
  `EndpointId`, and discovery finds its current address.
- **Only processes of the same user can connect.** A pipe accepts connections only from processes that run as the user that created
  it.
- **It works on Windows, Linux and macOS.** On Linux and macOS, .NET implements pipes as Unix domain sockets.

## The interprocess registry

Endpoints announce their addresses in an `InterprocessEndpointRegistry`, and find other endpoints there. The registry is a file on
the machine. The other processes see each announcement immediately.

- **Its name and directory identify the application.** All processes on the machine that open a registry with the same name, in the
  same directory, find each other's endpoints, whatever their user or login session. Use a different registry for each application.
- **`ParticipateIn(registry)` does two things:** the endpoint discovers others through the registry, and announces itself in it. To do
  only one of these, use `DiscoverEndpointsThrough` or `AnnounceAddressTo`.
- **The addresses of a crashed process are removed.** The registry records which process made each announcement, and never lists the
  address of a process that no longer runs.
- **Versions of Compze with different registry formats don't find each other.** When you upgrade to a version with a new format,
  endpoints find each other again when they all use it. Exactly-once delivery then continues from what their outboxes and inboxes
  contain.

An endpoint continuously updates its connections to match the registry. It connects to endpoints that appear, disconnects from those
that leave, and reconnects to one that restarts at a new address, which then receives the tessages that were waiting for it. An
announcement notifies the other processes immediately. A crash is detected within a second.

## An application of two processes

In this application, an indexer process reports its progress to a desktop process, with best-effort tevents. Neither process stores
anything, so neither needs a database.

The tessages and the identities of the two endpoints are in a [tapi](~/docs/concepts.md#tapi) that both processes reference: an
assembly that depends only on Compze.Tessaging.Abstractions. The identity of each endpoint is a separate type here, and not its
declaration, because the indexer refers to the desktop's endpoint, which only the desktop process declares:

[!code-csharp[](on-one-machine.cs#tapi)]

Both processes run their endpoints in the same environment:

[!code-csharp[](on-one-machine.cs#environment)]

The desktop process handles the indexer's tevents, and a tommand that shows its window:

[!code-csharp[](on-one-machine.cs#desktop_process)]

The indexer process publishes the tevents:

[!code-csharp[](on-one-machine.cs#indexer_process)]

You can start the two processes in either order. The indexer requires the desktop's endpoint. So the tevents that it publishes before
it has discovered the desktop are held, and are delivered after the discovery. For tommands and tueries that are sent before their
handlers are discovered, see [Readiness and waiting sends](readiness-and-waiting-sends.md).

## Handing an endpoint over to its successor

When an application updates itself, the old process stops its endpoint, and a new process starts it again. Meanwhile, the registry
lists no address for the endpoint. This doesn't affect other endpoints: they wait for it, so
[none of their calls is lost](readiness-and-waiting-sends.md#calls-during-a-restart), and their tevents are held for it. But a program
that [looks up the endpoint](#calling-endpoints-from-a-process-that-hosts-none), and starts it if it isn't running, would find no
address and start a second instance.

- **To prevent this, stop the endpoint with `HandOverToSuccessorAsync`.** It stops the endpoint as `StopAsync` does, except that it
  [cancels slow tueries](readiness-and-waiting-sends.md#slow-tueries-in-a-handover), and marks in the registry that a successor will
  start. The mark is removed when the successor announces the endpoint, or when the time that you pass has
  expired. It remains if the old process exits before that.
- **An exactly-once endpoint that hands over between processes sets the mark automatically** when its successor requests the endpoint.
  The mark then expires after the `timeout` that the stopping endpoint passed to `EnableProcessHandover`. See
  [Endpoints](endpoints.md#the-lifecycle).

[!code-csharp[](on-one-machine.cs#handing_over)]

In a test with a simulated clock, open every instance of the registry with the same clock, using
`InterprocessEndpointRegistry.OpenOrCreate(registryName, directory, clock)`. The registry stores the UTC time when the handover ends.
Use a separate directory for the test, so that processes that use system time don't misinterpret it. An announcement ends a waiting
look-up even if the test clock doesn't advance.

## Calling endpoints from a process that hosts none

A process that only calls endpoints, such as a command-line tool or a user interface, doesn't need an endpoint. Use a
`TypermediaClient`, which finds endpoints through the registry in which they announce themselves. This tool makes the desktop show its
window:

[!code-csharp[](on-one-machine.cs#client_process)]

- **Its `Navigator` works like that of an endpoint.** A call waits until the endpoint that it goes to has been discovered, also while a
  new process replaces that endpoint's process. See [Readiness and waiting sends](readiness-and-waiting-sends.md#waiting-sends) and
  [Navigating a typermedia API](~/docs/typermedia/navigating.md).
- **Dispose the client before the registry.** The client uses the registry until it is disposed, and doesn't dispose it. An application
  that uses one client as long as it runs disposes both when it stops.
- **The client continues to work if it can't read the registry.** It calls the endpoints that it knows, and tries to read the registry
  again. If a call then [finds no endpoint](readiness-and-waiting-sends.md#when-no-handler-comes-in-time), the exception's message says
  why the registry couldn't be read.

If a program must know whether an endpoint is running, such as to start it if it isn't, look up its `EndpointId` with the registry's
`GetAddressAsync`:

[!code-csharp[](on-one-machine.cs#looking_up)]

- **During a handover, it waits for the successor.** It returns the successor's address, or null if the successor's time expires.
- **Otherwise, it returns immediately:** the endpoint's address, or null.

You can call the desktop right after you have started it. The call waits until the desktop's endpoint can be reached.

## Exactly-once across processes

Exactly-once endpoints need a domain database. The [environment on the Endpoints page](endpoints.md#the-environment) declares one. An
exactly-once endpoint runs in one process at a time, so two processes that share a domain database must host different endpoints.

## Across machines

Named pipes, `NamedPipeEndpointTransport()`, reach only endpoints on the same machine. TCP, `TcpEndpointTransport(listenAddress)`, also
reaches endpoints on other machines.

The interprocess registry lists the endpoints of one machine. For endpoints at addresses that you know, such as on a server, use
`IEndpointRegistry.FromAddresses(...)`. It is a registry that always lists the addresses that you pass. A `TypermediaClient`, or an
endpoint with `DiscoverEndpointsThrough`, finds the endpoints through it, including those that start later.

If you don't know the addresses in advance, endpoints on several machines can discover each other through a registry server. One
process hosts the server, at an address that all the machines can connect to:

[!code-csharp[](on-one-machine.cs#registry_server)]

The other processes open a registry on the server by name. Their endpoints use it like the interprocess registry, with
`ParticipateIn(registry)`:

[!code-csharp[](on-one-machine.cs#network_registry)]

- **The name identifies the application.** Processes discover each other's endpoints only if they open the same name on the same server.
- **An address is listed while the process that announced it is connected to the server.** If the process ends, its addresses are removed
  immediately. If its machine fails or loses the network, they are removed after about ten seconds.
- **You can start the server last.** A registry that isn't connected to the server tries to connect every second, and announces its
  endpoints when it succeeds.
- **The server must keep running.** A registry that isn't connected to the server lists no endpoints. The endpoints that use it then lose
  their connections to each other, and connect again when the server is back.
- **The server can stop by itself,** if the operating system doesn't let it accept connections. Its `Stopped` task then faults.
- **The connections are neither authenticated nor encrypted,** and the same applies to the TCP transport. Use both only on networks where
  this is acceptable.
