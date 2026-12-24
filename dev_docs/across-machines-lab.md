# The across-machines lab

The lab machine for testing Compze's endpoints across machines is a Hyper-V virtual machine, in `C:\CompzeVMLab`, and the lab program (`test/Compze.Tests.AcrossMachines.Lab`) hosts an endpoint over TCP in it and converses with that endpoint from the host: the machine whose Hyper-V runs the lab machine. The commands need membership of the Hyper-V Administrators group.

The lab machine and its host share a network of their own, the same on every host: the Hyper-V switch `Lab NAT`, an Internal switch whose subnet, 10.77.42.0/24, the host translates to its own network, so that the lab machine reaches the internet through it. The host is 10.77.42.1 there. There is no DHCP server. `C-VM-CreateLabMachine` configures the lab machine with its reserved static address, 10.77.42.10. The host's firewall lets in whatever comes from the subnet, through the rule "Lab NAT guests may reach this computer".

The switch, the translation and the firewall rule are set up once for each host, from an elevated process, and stay as they are when the host restarts: [Hyper-V networking for the lab](hyperv-nat-network.md) says how. No `C-VM-*` command makes them: how far its virtual machines may reach into a computer is its owner's decision. `C-VM-TestLabNetwork` reports whether the lab machine and the host reach each other. (Until 2026-12-02 the lab machine was on Hyper-V's Default Switch, whose subnet and network adapter Windows makes anew each time the host starts: the host's firewall rule named that adapter, and held until the next restart.)

## The lab machine on another machine's Hyper-V

The development machine's `C:\CompzeVMLab\hyper-v-host.json` selects threadripper as the Hyper-V host. `ComputerName` holds its address and `CredentialFile` holds the absolute path to `%LOCALAPPDATA%\CompzeVMLab\threadripper-credential.xml`. Save that Hyper-V administrator credential with `Export-Clixml` on the development machine as the Windows user who runs the lab commands.

Each `C-VM-*` command copies the files it reads to `C:\CompzeVMLab\hyper-v-host-scripts\<worktree>` on the configured host, then runs there in PowerShell 7 over WinRM. Both sides of a conversation run there, so only that host can reach the endpoint address the command returns. Without a host configuration, or with `-OnThisMachine`, commands use the local Hyper-V host. The development machine has an existing lab machine. Creating another there requires a local source VM.

Host prerequisites

- **WinRM** (`Enable-PSRemoting`, its network profile Private), its address in this computer's WinRM `TrustedHosts`, and its `C$` share reachable from here.
- **PowerShell 7 and the .NET runtime the projects target.**
- **This computer's Hyper-V guardian certificates**, imported into its `Shielded VM Local Certificates` store: the source machine's virtual TPM is sealed to them, and so is the lab machine's.
- **Compze's source VM and its guest credential.** On threadripper, Hyper-V stores `Compze-LabSource-Win11-24H2` under `C:\CompzeVMLab\source-machine`. Its `24H2-baseline` checkpoint contains a shut-down guest. `C:\CompzeVMLab\source-guest-credential.json` holds the credential for that guest.
- **Its own lab machine,** made there by `C-VM-CreateLabMachine`, and its own `Lab NAT` network, set up as above.

## Saving the source guest credential

When provisioning a source VM, run this in PowerShell 7 on its Hyper-V host and enter the guest account at the prompt. The JSON stores the account in plain text and encrypts the UTF-8 password with the host's DPAPI machine key. WinRM can then use it after a host restart, before anyone signs in. Anyone who can read the file on that host can decrypt it.

```powershell
$guest = Get-Credential -Message 'Account in the source VM'
$encrypted = [Security.Cryptography.ProtectedData]::Protect(
    [Text.Encoding]::UTF8.GetBytes($guest.GetNetworkCredential().Password),
    $null, [Security.Cryptography.DataProtectionScope]::LocalMachine)
@{
    UserName = $guest.UserName
    PasswordEncryptedForThisMachine = [Convert]::ToBase64String($encrypted)
} | ConvertTo-Json | Set-Content -LiteralPath 'C:\CompzeVMLab\source-guest-credential.json'
```

## Lab commands

- **C-VM-CreateLabMachine** - Clones the source checkpoint, copies its guest credential to `C:\CompzeVMLab\guest-credential.json` and prepares the clone's Windows (computer name, automatic updates disabled, lab network address, firewall and the host's .NET runtime without ASP.NET Core). It then takes the lab machine's own `baseline` checkpoint. Creation takes a few minutes.
  - `-SourceMachine`, `-SourceCheckpoint`, `-SourceGuestCredentialPath` select a different source VM, checkpoint or credential on the Hyper-V host.

- **C-VM-StartLabMachineFromBaseline** - Restores the `baseline` checkpoint, boots the lab machine and waits until its Windows is up. Whatever ran in it before is discarded
  - `-GuestClockAheadByMinutes <n>` - Sets the lab machine's clock that many minutes ahead of the host's, behind it when negative, and maintains that offset to test Compze between machines whose clocks disagree

- **C-VM-TestLabNetwork** - Tests connectivity in both directions between host and guest, downloads a file from the internet on both and reports the results. Run it when the two cannot reach each other, or when a download in the lab machine stalls
  - `-FileToDownload` - The address of the file both sides download

- **C-VM-StartLabEndpoint** - Copies the built lab program into the lab machine and starts it there serving the lab endpoint; returns the endpoint's address, which the lab program's `converse` command on the host takes
  - `-RegistryServerAddress` - The address and port of the lab's registry server, such as `10.77.42.1:51000`: the lab endpoint then participates in the lab registry there, whether or not the server is up yet

- **C-VM-TestLabEndpointInterruptions** - Holds a conversation with the lab endpoint from the host across an interruption of the lab machine, and writes one timeline: what was done to the machine, and what each tuery experienced
  - `-LabEndpointAddress` - Converse as a pure client using the address `C-VM-StartLabEndpoint` returned
  - `-ThroughRegistry` - Converse as an endpoint with no configured peer address. It hosts the lab's registry server on this computer and finds the lab endpoint through the lab registry. The command starts the lab endpoint itself
  - `-Interruption` - `Pause`, `DisconnectNetwork`, `TurnOff`, `KillLabProgram`, or with `-ThroughRegistry` also `RestartLabProgram`; `Never` does nothing to the machine, for a conversation to compare the others with
  - `-UsePermanentGuestNeighborEntry` - Gives the host a permanent entry for the lab machine in its neighbor cache during the run. Without it, Windows marks an unresponsive guest unreachable after about ten seconds and stops sending directly to it until it receives a request from the guest. After a pause the host's first connection attempts get no response for ten seconds or more. With it the host goes on sending, as to a machine beyond a router
  - `-ConversationOptions` - Options for the lab program's `converse` command, such as `'--tueries-per-round', '8'`
  - `-SecondsBeforeInterruption`, `-InterruptionSeconds`, `-SecondsAfterRecovery`, `-ShowFullExceptions`

- **C-VM-RemoveLabMachine** - Removes the lab machine, its checkpoints and its disk
