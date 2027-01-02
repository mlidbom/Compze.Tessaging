# The across-machines lab

The lab tests Compze's endpoints across machines. It has two parts:

- **The lab machine** is a Hyper-V virtual machine. Its files are in `C:\CompzeVMLab` on its Hyper-V host.
- **The lab program,** `test/Compze.Tests.AcrossMachines.Lab`, hosts an endpoint over TCP in the lab machine, and communicates with it from the development machine.

The lab machine is an ordinary computer on the home network. An External Hyper-V switch connects it, and the router's DHCP server gives it an address each time it boots. The development machine connects to it directly, whichever machine's Hyper-V runs it.

| Virtual machine | Hyper-V host | Purpose |
| --- | --- | --- |
| `cz-vm-tr-1` | threadripper | The lab machine that the commands use by default |
| `cz-vm-ws-1` | The development machine | The lab machine that the commands use with `-OnThisMachine` |
| `cz-vm-tr-source` | threadripper | The source that `C-VM-CreateLabMachine` clones. It has no network |

Each virtual machine has the same name in Hyper-V, in its Windows and on the network. The commands don't use the name on the network, because Windows often fails to resolve the name of a virtual machine. They query Hyper-V for the current address.

## The commands run on the development machine

Only the operations of Hyper-V run on the Hyper-V host, as short remote commands over WinRM. Commands in the lab machine's Windows also go that way, through PowerShell Direct, so they work without a network. Files are copied with robocopy, directly into the lab machine's `C$` share.

On the development machine, `C:\CompzeVMLab\hyper-v-host.json` selects threadripper as the Hyper-V host. `ComputerName` contains its address, and `CredentialFile` contains the absolute path of `%LOCALAPPDATA%\CompzeVMLab\threadripper-credential.xml`. Save the credential of an administrator of threadripper there with `Export-Clixml`, on the development machine, as the Windows user who runs the lab commands. Without the file `hyper-v-host.json`, or with `-OnThisMachine`, the commands use the local Hyper-V.

The development machine needs:

- **Membership of the Hyper-V Administrators group,** for `-OnThisMachine`.
- **An inbound firewall rule for `C:\Program Files\dotnet\dotnet.exe`,** which allows TCP on private networks. The lab machine connects to the lab's registry server and to the conversing endpoint, and `dotnet` runs both. Without a rule for the program, Windows shows a prompt that covers the whole screen when the program begins to listen. Approving that prompt creates the rule. `C-VM-TestLabNetwork` needs the same rule for `pwsh.exe`.

## A new Hyper-V host

The host needs:

- **The External switch `Home network`.** Run this command as an administrator. It interrupts the host's network for some seconds, and moves the host's IP configuration to the new adapter `vEthernet (Home network)`. Check afterwards that Windows still classifies the network as Private.

  ```powershell
  New-VMSwitch -Name 'Home network' -NetAdapterName '<the network card>' -AllowManagementOS $true
  ```

  A network card can have only one External switch, so all virtual machines of the host share it. On threadripper, Deskmancer's use it too.
- **WinRM,** if the host isn't the development machine: run `Enable-PSRemoting`, and set its network profile to Private. Its address must be in the `TrustedHosts` of WinRM on the development machine.
- **The Hyper-V guardian certificates of the machine that the source VM was created on,** imported into the host's `Shielded VM Local Certificates` store. The virtual TPM of the source machine is sealed to them, and therefore also that of the lab machine.
- **A source VM and its guest credential,** to create a lab machine from. On threadripper, the source VM is `cz-vm-tr-source`, in `C:\CompzeVMLab\source-machine`. In its checkpoint `baseline`, the guest is shut down. `C:\CompzeVMLab\source-guest-credential.json` contains the credential for the guest. The development machine has no source VM.

## After a pause

These are measurements between the development machine and `cz-vm-tr-1` from 2027-01-02, with pauses of 23 and 30 seconds. They show how quickly the two communicate again after the lab machine resumes.

- **A client with the configured address gets responses again within a second.** Each tuery opens a connection if it has none.
- **With the registry, it takes about 7 to 10 seconds.** The registry server closes its connection to the paused lab machine, and thereby removes the lab endpoint from the registry. After the resume, the lab machine detects the lost connection only through its keepalive, 5 to 10 seconds later. It then connects again, and the lab endpoint is discovered again. So after a pause of 30 seconds, a tuery can exceed the default handler-availability timeout of 30 seconds, and throw.
- **Windows marks the lab machine as unreachable about ten seconds after the pause begins, which causes no further delay.** At each connection attempt, it queries the network for the lab machine again.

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

- **C-VM-CreateLabMachine** clones the checkpoint of the source VM, copies its guest credential to `C:\CompzeVMLab\guest-credential.json`, connects the clone to the home network, and configures its Windows: the computer name, no automatic updates, the firewall, the `C$` share, and the development machine's .NET runtime without ASP.NET Core. It then creates the lab machine's own checkpoint `baseline`. This takes a few minutes.
  - `-SourceMachine`, `-SourceCheckpoint`, `-SourceGuestCredentialPath`: another source VM, checkpoint or credential on the Hyper-V host.
- **C-VM-StartLabMachineFromBaseline** restores the checkpoint `baseline`, starts the lab machine, and waits until its Windows is running and the development machine can connect to it. Everything that ran in it before is discarded.
  - `-GuestClockAheadByMinutes <n>`: sets the clock of the lab machine this many minutes ahead of the development machine's, or behind it if the number is negative, and maintains the difference. Use it to test Compze between machines whose clocks differ.
- **C-VM-TestLabNetwork** tests the connection between the development machine and the lab machine in both directions, downloads a file from the internet on both, and reports the results. Run it when the two can't reach each other, or when a download in the lab machine doesn't progress.
  - `-FileToDownload`: the address of the file that both download.
- **C-VM-StartLabEndpoint** copies the built lab program into the lab machine, and starts it there with the lab endpoint. It returns the endpoint's address, which the lab program's command `converse` takes on the development machine.
  - `-RegistryServerAddress`: the address and port of the lab's registry server, such as `192.168.0.3:51000`. The lab endpoint then participates in the lab registry there. The server doesn't have to be running yet.
- **C-VM-TestLabEndpointInterruptions** calls the lab endpoint from the development machine again and again while the lab machine is interrupted. It writes one timeline, which shows what was done to the machine and what happened to each tuery.
  - `-LabEndpointAddress`: calls as a client that isn't an endpoint, with the address that `C-VM-StartLabEndpoint` returned.
  - `-ThroughRegistry`: calls as an endpoint that has no configured address of its peer. It hosts the lab's registry server on the development machine, and discovers the lab endpoint through the lab registry. The command starts the lab endpoint itself.
  - `-Interruption`: `Pause`, `DisconnectNetwork`, `TurnOff`, `KillLabProgram` or, with `-ThroughRegistry`, also `RestartLabProgram`. `Never` does nothing to the machine, and provides a result with which to compare the others.
  - `-ConversationOptions`: options for the lab program's command `converse`, such as `'--tueries-per-round', '8'`.
  - `-SecondsBeforeInterruption`, `-InterruptionSeconds` and `-SecondsAfterRecovery`: the duration of each part.
  - `-RegistryServerPort`: the port of the registry server, with `-ThroughRegistry`. By default, Windows selects a free one.
  - `-ShowFullExceptions`: writes the complete exception for the first failure of each kind.
- **C-VM-RemoveLabMachine** removes the lab machine, its checkpoints and its disk.

All commands also have `-OnThisMachine`, which uses the Hyper-V of the development machine.
