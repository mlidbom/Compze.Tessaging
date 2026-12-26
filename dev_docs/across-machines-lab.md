# The across-machines lab

The lab tests Compze's endpoints across machines. It has two parts:

- **The lab machine** is a Hyper-V virtual machine. Its files are in `C:\CompzeVMLab`.
- **The lab program,** `test/Compze.Tests.AcrossMachines.Lab`, hosts an endpoint over TCP in the lab machine, and communicates with it from the host. In this document, the host is the machine whose Hyper-V runs the lab machine.

You must be a member of the Hyper-V Administrators group to use the commands.

The lab machine and its host have their own network, which is the same on every host. It is an internal Hyper-V switch named `Lab NAT`, with the subnet 10.77.42.0/24. The host translates the addresses of this subnet to its own network, so the lab machine can reach the internet through the host. The host has the address 10.77.42.1. There is no DHCP server, so `C-VM-CreateLabMachine` configures the lab machine with its reserved static address, 10.77.42.10. The host's firewall accepts all traffic from the subnet, because of the rule "Lab NAT guests may reach this computer".

The switch, the address translation and the firewall rule are created once for each host, from an elevated process, and remain when the host restarts: see [Hyper-V networking for the lab](hyperv-nat-network.md). No `C-VM-*` command creates them, because the owner of a computer decides how much its virtual machines may reach. `C-VM-TestLabNetwork` reports whether the lab machine and the host can reach each other.

## The lab machine on another machine's Hyper-V

On the development machine, `C:\CompzeVMLab\hyper-v-host.json` selects threadripper as the Hyper-V host. `ComputerName` contains its address, and `CredentialFile` contains the absolute path of `%LOCALAPPDATA%\CompzeVMLab\threadripper-credential.xml`. Save the credential of a Hyper-V administrator there with `Export-Clixml`, on the development machine, as the Windows user who runs the lab commands.

Each `C-VM-*` command copies the files that it reads to `C:\CompzeVMLab\hyper-v-host-scripts\<worktree>` on the configured host. It then runs there in PowerShell 7, over WinRM. Both endpoints that communicate with each other run there. So only that host can reach the endpoint address that a command returns. Without a configured host, or with `-OnThisMachine`, the commands use the local Hyper-V. The development machine already has a lab machine. To create another one there, you need a source VM on it.

The host needs:

- **WinRM:** run `Enable-PSRemoting`, and set its network profile to Private. Its address must be in the `TrustedHosts` of WinRM on this computer, and this computer must be able to access its `C$` share.
- **PowerShell 7, and the .NET runtime that the projects target.**
- **This computer's Hyper-V guardian certificates,** imported into its `Shielded VM Local Certificates` store. The virtual TPM of the source machine is sealed to them, and therefore also that of the lab machine.
- **Compze's source VM and its guest credential.** On threadripper, the source VM is `Compze-LabSource-Win11-24H2`, in `C:\CompzeVMLab\source-machine`. In its checkpoint `24H2-baseline`, the guest is shut down. `C:\CompzeVMLab\source-guest-credential.json` contains the credential for the guest.
- **Its own lab machine,** which `C-VM-CreateLabMachine` creates there, and its own `Lab NAT` network, set up as described above.

## Saving the source guest credential

When you set up a source VM, run this in PowerShell 7 on its Hyper-V host, and enter the account of the guest when you are prompted. The JSON file contains the user name as plain text, and the UTF-8 password encrypted with the host's DPAPI machine key. So WinRM can use it after the host has restarted, before anyone signs in. Anyone who can read the file on that host can decrypt it.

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

- **C-VM-CreateLabMachine** clones the checkpoint of the source VM, copies its guest credential to `C:\CompzeVMLab\guest-credential.json`, and configures Windows in the clone: the computer name, no automatic updates, the address in the lab network, the firewall, and the host's .NET runtime without ASP.NET Core. It then creates the lab machine's own checkpoint `baseline`. This takes a few minutes.
  - `-SourceMachine`, `-SourceCheckpoint`, `-SourceGuestCredentialPath`: another source VM, checkpoint or credential on the Hyper-V host.
- **C-VM-StartLabMachineFromBaseline** restores the checkpoint `baseline`, starts the lab machine, and waits until its Windows is running. Everything that ran in it before is discarded.
  - `-GuestClockAheadByMinutes <n>`: sets the clock of the lab machine this many minutes ahead of the host's, or behind it if the number is negative, and maintains the difference. Use it to test Compze between machines whose clocks differ.
- **C-VM-TestLabNetwork** tests the connection between host and guest in both directions, downloads a file from the internet on both, and reports the results. Run it when the two can't reach each other, or when a download in the lab machine doesn't progress.
  - `-FileToDownload`: the address of the file that both download.
- **C-VM-StartLabEndpoint** copies the built lab program into the lab machine, and starts it there with the lab endpoint. It returns the endpoint's address, which the lab program's command `converse` takes on the host.
  - `-RegistryServerAddress`: the address and port of the lab's registry server, such as `10.77.42.1:51000`. The lab endpoint then participates in the lab registry there. The server doesn't have to be running yet.
- **C-VM-TestLabEndpointInterruptions** calls the lab endpoint from the host again and again while the lab machine is interrupted. It writes one timeline, which shows what was done to the machine and what happened to each tuery.
  - `-LabEndpointAddress`: calls as a client that isn't an endpoint, with the address that `C-VM-StartLabEndpoint` returned.
  - `-ThroughRegistry`: calls as an endpoint that has no configured address of its peer. It hosts the lab's registry server on this computer, and discovers the lab endpoint through the lab registry. The command starts the lab endpoint itself.
  - `-Interruption`: `Pause`, `DisconnectNetwork`, `TurnOff`, `KillLabProgram` or, with `-ThroughRegistry`, also `RestartLabProgram`. `Never` does nothing to the machine, and provides a result with which to compare the others.
  - `-UsePermanentGuestNeighborEntry`: gives the host a permanent entry for the lab machine in its neighbor cache while the command runs. Without it, Windows marks a guest that doesn't respond as unreachable after about ten seconds, and sends nothing directly to it until it receives a request from the guest. So after a pause, the first connection attempts of the host get no response for ten seconds or more. With the entry, the host continues to send, as it would to a machine behind a router.
  - `-ConversationOptions`: options for the lab program's command `converse`, such as `'--tueries-per-round', '8'`.
  - `-SecondsBeforeInterruption`, `-InterruptionSeconds` and `-SecondsAfterRecovery`: the duration of each part.
  - `-RegistryServerPort`: the port of the registry server, with `-ThroughRegistry`. By default, Windows selects a free one.
  - `-ShowFullExceptions`: writes the whole exception when a tuery fails in a way for the first time.
- **C-VM-RemoveLabMachine** removes the lab machine, its checkpoints and its disk.

All commands also have `-OnThisMachine`, which uses the Hyper-V of this machine.
