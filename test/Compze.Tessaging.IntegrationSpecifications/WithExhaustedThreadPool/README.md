# Specifications that run with an exhausted thread pool

Each specification here runs one synchronous operation while the thread pool is exhausted: every thread-pool thread of the process is
blocked (`Testing.ExhaustedThreadPool`, in Compze.Threading.Testing, called through `Threading.ExhaustedThreadPoolBX`, in
Compze.Tests.Infrastructure). If the operation completes, it needs no thread-pool thread. An operation that waits for a thread-pool
thread stalls whenever the pool is busy, such as under load. Here, it always times out, and the exception contains the stack trace of
the waiting call. Two specifications exhaust the pool for another purpose: see [pending TCP connections](#pending-tcp-connections).

- **The list is complete by policy.** `CodePolicies.ExhaustedThreadPoolNamespacePolicy`, in Compze.Tessaging.Tests.CodePolicies, fails when
  a test project exhausts the pool outside its `WithExhaustedThreadPool` namespace, or when a specification here doesn't.
- **One class per surface, one fact per operation.** A gap is a surface without a class, or an operation without a fact.
- **If a stall has not been fixed yet, its specification is skipped.** The reason for the skip names the topic about the stall.
- **Run them** with `C-Test -Filter "FullyQualifiedName~.WithExhaustedThreadPool."`. The
  specifications for the database providers' own connections belong to Compze.DbPool.

On Linux with PostgreSQL, MySQL or SQL Server, start the filtered test run with
`DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS=1` in its environment. CI runs them in a test process of their own
with that setting. The ordinary test processes and the DbPool service use the runtime default.

## The checklist, 2026-12-04

This is the result on 2026-12-04. “passes” means that the specification passed on Linux and on Windows. On Linux, CI ran the
specifications with every DI container and all three transports. On Windows, CI ran them with SQLite, and Magnus's second workstation,
threadripper, ran them with the database servers. SQLite was tested both in memory and with files.

| Surface | Operation | SQLite | PostgreSQL | MySQL | SQL Server |
|---|---|---|---|---|---|
| `The_local_typermedia_navigators`, with synchronous handlers | the session's and the independent navigator's tuery and tommand | passes | passes | passes | passes |
| `The_local_typermedia_navigators`, with handlers registered in their asynchronous forms, which await | the same, but each call is rejected immediately | passes since 2026-12-03; stalled before | the same | the same | the same |
| `The_tevent_publishers`, with a synchronous participation handler | publish through the unit of work's and the independent publisher | passes | passes | passes | passes |
| `The_tevent_publishers`, with a participation handler registered in its asynchronous form, which awaits | the same, but each call is rejected immediately | passes since 2026-12-03; stalled before | the same | the same | the same |
| `The_remotable_typermedia_navigator_calling_another_process` | get, post with and without a result, navigate, a deadline passing, a cancel | passes | passes | passes | passes |
| `The_remotable_typermedia_navigator_calling_its_own_endpoint`, with synchronous handlers | get, post with and without a result, a deadline passing, a cancel | passes since 2026-12-03; stalled before | the same | the same | the same |
| `The_remotable_typermedia_navigator_calling_its_own_endpoint`, with handlers registered in their asynchronous forms | get, post with and without a result. Each call is rejected immediately | passes since 2026-12-03; stalled before | the same | the same | the same |
| `The_network_endpoint_registry` | open one on a registry server in another process, and list what another registry announced | passes | the same | the same | the same |
| `The_navigator_of_a_typermedia_client_calling_another_process` | a pure client's first get, which finds the endpoint and opens the connection to it | passes | the same | the same | the same |

## The stalls and their causes

What the stack trace of each stall showed, and the topic about it:

- **Synchronous calls of asynchronous handlers,** fixed 2026-12-03 in Compze.Tessaging: `LocalTypermediaNavigatorSession.Execute`
  and `UnitOfWorkTeventPublisher.Publish` waited for the handler's task. A synchronous `Get` or `Post` of a type that the
  endpoint serves itself waited for the asynchronous loopback. Now, a synchronous call runs only handlers that were registered in
  their synchronous form, on the calling thread. If a handler was registered in its asynchronous form, the call throws an exception
  before any handler runs.
  [A synchronous call that waits for an asynchronous handler: refuse it?](cloyt:topic?id=475f0f43cf5e4d8a8340058093a45a76).
- **The first `Connect` of a `TypermediaClient` over HTTP:** .NET opens every new HTTP/1.1 connection on a thread-pool thread
  (`HttpConnectionPool.InjectNewHttp11ConnectionAsync`), and the first `Connect` opened one. This was accepted for HTTP, so the
  specification was skipped for that transport. Named pipes and TCP passed. Compze removed its HTTP transport on 2026-12-05, and
  `TypermediaClient` no longer has the method `Connect`.
  [Tessaging: synchronous calls that need no thread-pool thread?](cloyt:topic?id=274330df508746019883f3673acaf4b2).
- **Linux database sockets.** With the runtime default, a synchronous call on a server connection can wait for a worker
  to receive its reply. CI observed this even on connections used only synchronously. Inline socket completions let the
  socket event thread wake the caller. The [Linux socket investigation](https://github.com/mlidbom/Compze/blob/main/dev_docs/synchronous-database-sockets-on-linux.md)
  records the driver behavior and the experiments.
  [Linux: a synchronous database call after asynchronous use of its connection rarely needs a pool thread](cloyt:topic?id=f524b819fa394b3895c9023481a26c01).

## Pending TCP connections

Two specifications exhaust the pool so that a TCP listener in this process can't accept connections while a client opens connections to
it and immediately resets them (`WithExhaustedThreadPool.TcpConnectionResetsBeforeAccept`). The reset connections remain in the listening
socket's queue, as they do whenever a server is too busy to accept them. On Windows, accepting such a connection fails, but this affects
only that connection. Each specification verifies that the listener still accepts later connections. Both failed on Windows before
2026-12-05, because the listeners then stopped accepting connections at the first such failure.

| Listener | After the pool is released |
|---|---|
| `An_endpoint_listening_over_TCP_whose_clients_reset_connections_waiting_to_be_accepted` | a client that connects after the resets receives a response |
| `An_endpoint_registry_server_whose_clients_reset_connections_waiting_to_be_accepted` | a registry that is opened after the resets lists an address that another registry announced |
