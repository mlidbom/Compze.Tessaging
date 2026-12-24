# Hacks and fragile ways

Where the code here depends on something that may change without notice, such as an operating system's interface that
its documentation reserves for itself. Each entry's code carries a `hack:` comment naming it, so that one search finds
every place: `grep -rn "hack:" src test Directory.Build.targets`.

### `msbuild-compile-inputs-hash`: compiling again when the compiler's features change

- **Does:** adds `$(Features)` to the item `CoreCompileCache` before the SDK's target `_GenerateCompileDependencyCache`
  hashes it into `obj/<project>.CoreCompileInputs.cache`, which decides whether an incremental build compiles again.
  `Directory.Build.targets`, target `CompzeCompileAgainWhenTheCompilerFeaturesChange`.
- **Depends on:** the names of that target and that item, both private to the SDK (`Microsoft.Common.CurrentVersion.targets`).
- **Fails:** loudly. `CompzeStopWhenTheCompilerFeaturesAreOutsideTheHash` stops the build before `CoreCompile` when
  `CoreCompileCache` lacks the features or holds none of the compiled files. Without it, a rename would leave each assembly compiled as
  it was after a build with `/p:CompzeRuntimeAsync=false`, or the reverse, silently.
- **Could replace it:** nothing documented, as of the .NET 11 SDK: the SDK hashes the defines and the language version,
  not the features.

### `windows-port-tracker-fails-a-random-port`: binding a listener to a random port once more

- **Does:** when a bind to port 0 fails with `SocketError.NoBufferSpaceAvailable` (WSAENOBUFS, 10055), binds a new socket
  once more. `src/Compze.Tessaging/_internal/Transport/Tcp/TcpListeningSocket.cs`, which the TCP transport's listener and
  Compze.Hosting's `EndpointRegistryServer` start listening with. The specifications' stand-ins retry the same way, since
  they can't reach Compze's internals: `test/Compze.Tests.Infrastructure/Net/EphemeralPortTcpListener.cs`.
- **Works around:** a defect in Windows' flow steering engine (`fse.sys`) when its port tracker is on
  (`PortTrackerEnabledMode=2`), as it is with Hyper-V. When Windows picks the random port 65535, the number wraps to 0, the
  tracker rejects it, and the bind fails as if the ports had run out. Measured on Magnus's machine, 2026-12-08: 13 failures
  in about 290,000 binds to port 0, about the 1 in 16,384 the wrap predicts, while 15,000 ports were free. The analysis is
  on topic 234f21448098458793ffdcbd0790bdeb, the fix on topic 11e2ab9ec1e248e89d998b015f8566a4.
- **Depends on:** the defect failing one random pick, not the next: the second bind picks another port.
- **Fails:** a real shortage of ports fails the second bind too, and the start fails with that bind's exception, as
  without the workaround. Each retry logs a line at the information level.
- **Could replace it:** nothing on our side; Windows fixing the defect makes the retry never fire.
