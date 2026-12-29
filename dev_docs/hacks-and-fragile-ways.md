# Hacks and fragile ways

This document lists the places where our code depends on something that can change without notice, such as an interface
of an operating system that isn't documented for our use. The code of each entry has a `hack:` comment with the name of
the entry. So one search finds all of them: `grep -rn "hack:" src test Directory.Build.targets`.

### `msbuild-compile-inputs-hash`: compiling again when the compiler's features change

- **What it does:** it adds `$(Features)` to the item `CoreCompileCache` before the SDK's target
  `_GenerateCompileDependencyCache` runs. That target computes a hash of the item, and writes it to
  `obj/<project>.CoreCompileInputs.cache`. The hash determines whether an incremental build compiles again. This is the
  target `CompzeCompileAgainWhenTheCompilerFeaturesChange` in `Directory.Build.targets`.
- **What it depends on:** the names of that target and that item. Both are internal to the SDK
  (`Microsoft.Common.CurrentVersion.targets`).
- **How it fails:** with an error. If `CoreCompileCache` doesn't contain the features, or contains none of the compiled
  files, `CompzeStopWhenTheCompilerFeaturesAreOutsideTheHash` stops the build before `CoreCompile`. Without this check,
  a change of these names in the SDK would have no visible effect. After a build with `/p:CompzeRuntimeAsync=false`, a
  build without it would then silently use the old assemblies, and the other way round.
- **What could replace it:** nothing that is documented, as of the .NET 11 SDK. The SDK includes the defined constants
  and the language version in the hash, but not the features.

### `windows-port-tracker-fails-a-random-port`: binding a listener to a random port a second time

- **What it does:** if binding a socket to port 0 fails with `SocketError.NoBufferSpaceAvailable` (WSAENOBUFS, 10055),
  it binds a new socket once more. This is in `src/Compze.Tessaging/_internal/Transport/Tcp/TcpListeningSocket.cs`. The
  listener of the TCP transport and `AcrossMachines.EndpointRegistryServer`, in Compze.Hosting, use it to start
  listening. The test doubles in the specifications can't access Compze's internals, so they do the same in
  `test/Compze.Tests.Infrastructure/Net/EphemeralPortTcpListener.cs`.
- **What it works around:** a defect in the flow steering engine of Windows (`fse.sys`), when its port tracker is on
  (`PortTrackerEnabledMode=2`), as it is with Hyper-V. If Windows randomly selects port 65535, the number overflows to 0.
  The port tracker rejects this, and the bind fails as if no ports were available. On Magnus's machine, 13 of about
  290,000 binds to port 0 failed on 2026-12-08, while 15,000 ports were available. The overflow predicts about 1 in
  16,384. The analysis is on the topic [Why Windows says the ports ran
  out](cloyt:topic?id=234f21448098458793ffdcbd0790bdeb), and the fix on [Compze: retry a listener's bind that Windows'
  port tracker fails](cloyt:topic?id=11e2ab9ec1e248e89d998b015f8566a4).
- **Outgoing connects have no such workaround, and need none:** the defect fails them too, when Windows selects their
  port randomly, which it rarely does by itself. DbPool measured it on 2026-12-29: with random ports, 22 of 300,000
  connects failed with 10055, and with the ports that Windows selects by itself, none of 475,000. See the entry of the
  same name in Compze.DbPool's `dev_docs/hacks-and-fragile-ways.md`. Our callers of `TcpConnection.Connect` try again
  whatever the reason. A request is sent over a second connection
  (`ClientConnection.CanReconnect`), and `AcrossMachines.NetworkEndpointRegistry` connects again after a second. One
  case isn't covered: if the server's host name has several addresses, and the attempt at a later address is refused,
  `TcpHostConnector.Connect` reports only that refusal, after which a request gets no second connection.
- **What it depends on:** that the defect affects only the one random selection. The second bind selects another port.
- **How it fails:** if there really are no available ports, the second bind fails too. The start then fails with its
  exception, as it would without the workaround. Each retry is logged at the information level.
- **What could replace it:** nothing in our code. If Windows fixes the defect, the retry never runs.
