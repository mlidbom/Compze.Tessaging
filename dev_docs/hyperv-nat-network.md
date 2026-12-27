# Hyper-V networking for the across-machines lab

`Lab NAT` is an internal Hyper-V switch. Each guest can reach its host at a fixed address. WinNAT translates the guests' outgoing traffic to the LAN, including DNS. The Windows Firewall rule for incoming traffic identifies the guests by their subnet, and not by a network adapter. So it remains valid when Windows creates adapters again at the start of the host, as it does for the Default Switch.

| Setting | WORKSTATION and THREADRIPPER |
| --- | --- |
| Hyper-V switch and WinNAT network | `Lab NAT` on each host |
| Guest subnet | `10.77.42.0/24` |
| Host address and guest default gateway | `10.77.42.1` |
| Guest DNS server | the DNS servers that the host uses when `C-VM-CreateLabMachine` creates the guest, currently `192.168.0.1` (the LAN router) |
| Address reserved for `Compze-Win11-24H2` | `10.77.42.10/24` |
| Address reserved for a disposable connectivity test | `10.77.42.254/24` |
| Inbound firewall rule | `LabNAT-Guests-To-Host`, any protocol and port, all profiles, source `10.77.42.0/24` |

The switches of the two hosts are separate networks, so both hosts can use the same addresses. Neither the internal switch nor WinNAT provides DHCP. So the address, the gateway and the DNS server of a guest must be set inside the guest. The checkpoint `baseline` of the lab machine must contain these settings, so that they are still there when it is restored.

## Recreate the network on a host

First run these commands in PowerShell as an administrator. Check that `10.77.42.0/24` isn't used by any route of the host, any HNS network, or any address pool of a VPN, Docker or WSL. Windows supports only one internal WinNAT prefix per host. If `Get-NetNat` returns a network, find out what uses it before you continue. The Default Switch uses Internet Connection Sharing, and can exist beside `Lab NAT`. See [Microsoft's guide to Hyper-V NAT](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/setup-nat-network).

```powershell
Get-VMSwitch
Get-NetIPAddress -AddressFamily IPv4 -IncludeAllCompartments
Get-NetRoute -AddressFamily IPv4 -IncludeAllCompartments
Get-HnsNetwork | Select-Object Name, Type, @{Name='Prefixes'; Expression={$_.Subnets.AddressPrefix}}
Get-NetNat
```

On a new host, run all of the commands below. They create the switch, the host's address, the address translation and the firewall rule. On a host that is already partly configured, check first which of these exist, and run only the commands for the missing ones. The commands don't depend on any VM.

```powershell
$ErrorActionPreference = 'Stop'
New-VMSwitch -Name 'Lab NAT' -SwitchType Internal
$adapter = Get-NetAdapter -Name 'vEthernet (Lab NAT)'
New-NetIPAddress -InterfaceIndex $adapter.ifIndex -IPAddress 10.77.42.1 -PrefixLength 24
New-NetNat -Name 'Lab NAT' -InternalIPInterfaceAddressPrefix '10.77.42.0/24'
New-NetFirewallRule -PolicyStore PersistentStore -Name 'LabNAT-Guests-To-Host' `
    -DisplayName 'Lab NAT guests may reach this computer' -Direction Inbound `
    -Action Allow -Profile Any -Protocol Any -RemoteAddress '10.77.42.0/24'
```

## Verify from a guest, including after a host restart

On the host, wait until the `AddressState` of the gateway is `Preferred` before you start a listener. Immediately after `New-NetIPAddress`, Windows may still be checking whether another device uses the address.

```powershell
Get-NetIPAddress -InterfaceAlias 'vEthernet (Lab NAT)' -IPAddress 10.77.42.1 |
    Select-Object IPAddress, AddressState
```

Then start a temporary TCP listener at the address of the gateway. It waits for up to one minute, and prints the address of the guest that connects.

```powershell
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Parse('10.77.42.1'), 49197)
$listener.Start()
try {
    $connection = $listener.AcceptTcpClientAsync()
    if (-not $connection.Wait(60000)) { throw 'No guest connected within one minute.' }
    $client = $connection.Result
    try { $client.Client.RemoteEndPoint } finally { $client.Dispose() }
} finally { $listener.Stop() }
```

While the listener waits, run these two commands inside a Windows guest that is connected to `Lab NAT`. Check that `TcpTestSucceeded` is true, that the host printed the fixed address of the guest, and that the DNS server returned an address. The DNS query goes through the address translation to the LAN. Repeat both checks after the host has restarted.

```powershell
Test-NetConnection 10.77.42.1 -Port 49197
Resolve-DnsName example.org -Type A -Server 192.168.0.1 -DnsOnly
```

If a host still has the earlier firewall rule for guests on the Default Switch, remove it when no guest needs it any more, and the checks above have succeeded.

```powershell
Get-NetFirewallRule -PolicyStore PersistentStore `
    -DisplayName 'Hyper-V guests on the Default Switch may reach this computer' |
    Remove-NetFirewallRule
```
