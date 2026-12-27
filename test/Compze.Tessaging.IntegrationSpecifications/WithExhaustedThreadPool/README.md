# Specifications that run with an exhausted thread pool

Each specification here runs one synchronous operation while the thread pool is exhausted: every thread-pool thread of the process is
blocked (`Testing.ExhaustedThreadPool`, in Compze.Threading.Testing, called through `Threading.ExhaustedThreadPoolBX`, in
Compze.Tests.Infrastructure). If the operation completes, it needs no thread-pool thread. An operation that waits for a thread-pool
thread stalls whenever the pool is busy, such as under load. Here, it always times out, and the exception contains the stack trace of
the waiting call. Two specifications exhaust the pool for another purpose: see [pending TCP connections](#pending-tcp-connections).

- **This namespace is complete by policy.** `CodePolicies.ExhaustedThreadPoolNamespacePolicy`, in Compze.Tessaging.Tests.CodePolicies, fails when
  a test project exhausts the pool outside its `WithExhaustedThreadPool` namespace, or when a specification here doesn't.
- **One class per surface, one fact per operation.** A gap is a surface without a class, or an operation without a fact.
- **If a stall has not been fixed yet, its specification is skipped.** The reason for the skip names the topic about the stall.
- **Run them** with `C-Test -Filter "FullyQualifiedName~.WithExhaustedThreadPool."`. The
  specifications for the database providers' own connections belong to Compze.DbPool.

On Linux with PostgreSQL, MySQL or SQL Server, start the filtered test run with
`DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS=1` in its environment. With the runtime default, a synchronous call to the database
server can wait for a thread-pool thread to receive its reply; with this setting, .NET's socket event thread wakes the caller itself.
The [Linux socket investigation](https://github.com/mlidbom/Compze/blob/main/dev_docs/synchronous-database-sockets-on-linux.md)
describes the cause and the experiments. CI runs the specifications in a test process of their own with that setting. The ordinary
test processes and the DbPool service use the runtime default.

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
