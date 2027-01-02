function C-VM-CreateLabMachine {
    <#
    .SYNOPSIS
    Creates the lab machine: the Hyper-V virtual machine Compze's endpoints run in when they are tested across machines

    .DESCRIPTION
    Clones a checkpoint of another virtual machine on the same Hyper-V host, whose Windows must sign its account in by
    itself, connects the clone to the home network, and prepares its Windows (its guest) for Compze:

      - a computer name of its own, so it and its source can be on a network together
      - no automatic Windows updates, which would load it and restart it in the middle of a run
      - a boot that always reaches Windows: the account's password never expires, and a boot after a power-off goes on
        into Windows instead of into automatic repair
      - a firewall that lets in TCP from the home network: an endpoint listens at a port Windows picks as it starts, so
        no rule can name the port
      - the C$ share for the account, so that files are copied into it as into any other computer on the network
      - this machine's own .NET runtime, and nothing more of .NET: no ASP.NET Core runtime, so whatever runs in the guest
        proves it needs none

    Its address comes from the router's DHCP server each time it boots.

    Then it shuts the guest down and takes the 'baseline' checkpoint, which every run starts from
    (C-VM-StartLabMachineFromBaseline).

    The source machine is read, never changed, and nothing is downloaded. Takes a few minutes. Needs membership of the
    Hyper-V Administrators group.

    .PARAMETER SourceMachine
    The virtual machine to clone.

    .PARAMETER SourceCheckpoint
    The checkpoint of it to clone: one of a guest that was shut down, so the clone boots instead of resuming.

    .PARAMETER SourceGuestCredentialPath
    The credential of the source guest's account, saved on the Hyper-V host with that host's DPAPI machine key.
    See "Saving the source guest credential" in dev_docs/across-machines-lab.md. The clone has the same account, so creation
    copies this file to guest-credential.json in the lab folder there.

    .PARAMETER DotNetChannel
    The channel of the .NET runtime the guest gets, such as 11.0: the newest runtime of that channel installed on this
    machine. By default the one the repository's projects target.

    .PARAMETER OnThisMachine
    Create the lab machine on this machine's Hyper-V, even when the lab's folder names another machine's (Get-LabMachine).
    The source machine and the credential must then be on this machine.

    .EXAMPLE
    C-VM-CreateLabMachine
    Clones the baseline checkpoint of cz-vm-tr-source on the configured Hyper-V host.
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param(
        #refactor: the development machine has no source VM. Creating a lab machine there with -OnThisMachine needs one.
        [string]$SourceMachine = 'cz-vm-tr-source',
        [string]$SourceCheckpoint = 'baseline',
        [string]$SourceGuestCredentialPath = 'C:\CompzeVMLab\source-guest-credential.json',
        [string]$DotNetChannel = (Get-TargetedDotNetChannel),
        [switch]$OnThisMachine
    )

    $ErrorActionPreference = 'Stop'
    $machine = Get-LabMachine -OnThisMachine:$OnThisMachine

    if (Invoke-OnHyperVHost -Machine $machine -ArgumentList $machine.Name { param($name) [bool](Get-VM | Where-Object Name -eq $name) }) {
        Write-CommandFailure -Command $PSCmdlet -Message "The lab machine '$($machine.Name)' already exists. C-VM-RemoveLabMachine removes it."
        return
    }

    # Export-VMSnapshot writes the checkpoint as a machine of its own, its disk merged into one file, which Import-VM then
    # copies under a new id. The copy is named after the checkpoint, and its disk after the source.
    function Copy-CheckpointAsTheLabMachine {
        Invoke-OnHyperVHost -Machine $machine -ArgumentList $machine.Name, $machine.LabFolder, $machine.MachineFolder, $machine.Switch, $SourceMachine, $SourceCheckpoint -ScriptBlock {
            param($name, $labFolder, $machineFolder, $switch, $sourceMachine, $sourceCheckpoint)
            $exportFolder = Join-Path $labFolder 'export-of-the-source-checkpoint'
            New-Item -ItemType Directory -Path $exportFolder -Force | Out-Null
            try {
                Export-VMSnapshot -VMName $sourceMachine -Name $sourceCheckpoint -Path $exportFolder
                $exportedConfiguration = Get-ChildItem (Join-Path $exportFolder "$sourceMachine\Virtual Machines") -Filter *.vmcx
                $imported = Import-VM -Path $exportedConfiguration.FullName -Copy -GenerateNewId `
                    -VirtualMachinePath $machineFolder -VhdDestinationPath (Join-Path $machineFolder 'Virtual Hard Disks') `
                    -SnapshotFilePath $machineFolder -SmartPagingFilePath $machineFolder
            } finally {
                Remove-Item $exportFolder -Recurse -Force
            }
            Rename-VM -VM $imported -NewName $name
            Set-VM -Name $name -Notes "Compze's lab machine: its endpoints run here when they are tested across machines. Cloned $(Get-Date -Format 'yyyy-MM-dd') from the checkpoint '$sourceCheckpoint' of '$sourceMachine' by C-VM-CreateLabMachine."

            $disk = Get-VMHardDiskDrive -VMName $name
            $diskNamedAfterTheMachine = Join-Path (Split-Path $disk.Path -Parent) "$name.vhdx"
            Rename-Item -LiteralPath $disk.Path -NewName (Split-Path $diskNamedAfterTheMachine -Leaf)
            Set-VMHardDiskDrive -VMHardDiskDrive $disk -Path $diskNamedAfterTheMachine

            Connect-VMNetworkAdapter -VMName $name -SwitchName $switch
        }
    }

    function Copy-SourceGuestCredential {
        Invoke-OnHyperVHost -Machine $machine -ArgumentList $SourceGuestCredentialPath, $machine.GuestCredentialPath {
            param($source, $destination)
            Copy-Item -LiteralPath $source -Destination $destination -Force
        }
    }

    function Initialize-GuestForCompze {
        Invoke-InLabGuest -Machine $machine -ArgumentList $machine.Name -ScriptBlock {
            param($computerName)
            Rename-Computer -NewName $computerName -Force -WarningAction SilentlyContinue

            $automaticUpdatesPolicy = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU'
            New-Item -Path $automaticUpdatesPolicy -Force | Out-Null
            Set-ItemProperty -Path $automaticUpdatesPolicy -Name NoAutoUpdate -Value 1 -Type DWord

            Set-LocalUser -Name $env:USERNAME -PasswordNeverExpires $true
            & net accounts /maxpwage:unlimited | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "net accounts /maxpwage:unlimited failed (exit $LASTEXITCODE)." }
            & bcdedit /set '{current}' bootstatuspolicy IgnoreAllFailures | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "bcdedit /set bootstatuspolicy failed (exit $LASTEXITCODE)." }

            New-NetFirewallRule -DisplayName 'Compze lab: TCP from the home network' -Direction Inbound -Protocol TCP -RemoteAddress LocalSubnet -Action Allow | Out-Null
            # Without this, a local account that signs in over the network is no administrator, and has no C$ share.
            Set-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' -Name LocalAccountTokenFilterPolicy -Value 1 -Type DWord
        }
    }

    # The guest gets this machine's own .NET runtime, the one the build's tests ran on, as the files an installation of only
    # the runtime consists of: dotnet.exe, the newest host resolver and the runtime's shared framework. A program's
    # executable finds it in Program Files\dotnet with nothing registered.
    # Copied, not downloaded: the guest then runs the very runtime this machine built and tested with, and creating the
    # machine needs no download. (The download this replaced stalled on 2026-11-13, for a reason never found: the day
    # after it took half a second, also on a fresh clone's first boot.)
    function Copy-DotNetRuntimeIntoGuest {
        $installedDotNet = Split-Path (Get-Command dotnet).Source -Parent
        $newestFirst = { [version]($_.Name -replace '-.*$') }
        $runtime = Get-ChildItem (Join-Path $installedDotNet 'shared\Microsoft.NETCore.App') -Directory | Where-Object Name -like "$DotNetChannel.*" |
            Sort-Object $newestFirst -Descending | Select-Object -First 1
        if (-not $runtime) { throw "This machine has no .NET $DotNetChannel runtime under $installedDotNet\shared\Microsoft.NETCore.App." }
        $hostResolver = Get-ChildItem (Join-Path $installedDotNet 'host\fxr') -Directory | Sort-Object $newestFirst -Descending | Select-Object -First 1

        $runtimeOnlyInstallation = Join-Path ([IO.Path]::GetTempPath()) "Compze\dotnet-runtime-for-the-lab-guest-$([Guid]::NewGuid().ToString('N'))"
        try {
            New-Item -ItemType Directory -Path $runtimeOnlyInstallation -Force | Out-Null
            Copy-Item (Join-Path $installedDotNet 'dotnet.exe') $runtimeOnlyInstallation
            Copy-Item $hostResolver.FullName (Join-Path $runtimeOnlyInstallation "host\fxr\$($hostResolver.Name)") -Recurse
            Copy-Item $runtime.FullName (Join-Path $runtimeOnlyInstallation "shared\Microsoft.NETCore.App\$($runtime.Name)") -Recurse
            Copy-FolderIntoLabGuest -Machine $machine -Folder $runtimeOnlyInstallation -GuestFolder 'C:\Program Files\dotnet'
        } finally {
            Remove-Item $runtimeOnlyInstallation -Recurse -Force
        }
    }

    function Start-Guest {
        Invoke-OnHyperVHost -Machine $machine -ArgumentList $machine.Name { param($name) Start-VM -Name $name }
    }

    # Shut the guest down through Hyper-V's integration services, as from its Start menu, not a power-off.
    function Stop-GuestCleanly {
        Invoke-OnHyperVHost -Machine $machine -ArgumentList $machine.Name {
            param($name)
            Stop-VM -Name $name -Force
            $state = (Get-VM -Name $name).State
            if ($state -ne 'Off') { throw "'$name' did not shut down: it is $state." }
        }
    }

    function Assert-GuestIsPrepared {
        $guest = Invoke-InLabGuest -Machine $machine {
            [pscustomobject]@{
                ComputerName        = $env:COMPUTERNAME
                DotNetSharedRuntimes = @(Get-ChildItem "$env:ProgramFiles\dotnet\shared" | ForEach-Object { "$($_.Name) $((Get-ChildItem $_.FullName | ForEach-Object Name) -join ' ')" })
            }
        }
        if ($guest.ComputerName -ne $machine.Name) {
            throw "The guest's computer name is '$($guest.ComputerName)', not '$($machine.Name)'."
        }
        if ($guest.DotNetSharedRuntimes.Count -ne 1 -or $guest.DotNetSharedRuntimes[0] -notlike "Microsoft.NETCore.App $DotNetChannel.*") {
            throw "The guest should have the .NET $DotNetChannel runtime and nothing more of .NET. It has: $($guest.DotNetSharedRuntimes -join '; ')"
        }
    }

    Copy-CheckpointAsTheLabMachine
    Copy-SourceGuestCredential

    Start-Guest
    Wait-LabGuestIsUp -Machine $machine -Timeout ([timespan]::FromMinutes(5)) -BeforeItAcceptsConnections
    Initialize-GuestForCompze
    Stop-GuestCleanly
    Start-Guest # The computer name takes effect, and what the baseline holds is a guest that has booted as it will boot from then on.
    Wait-LabGuestIsUp -Machine $machine -Timeout ([timespan]::FromMinutes(5))
    Copy-DotNetRuntimeIntoGuest
    Assert-GuestIsPrepared

    Stop-GuestCleanly
    Invoke-OnHyperVHost -Machine $machine -ArgumentList $machine.Name, $machine.BaselineCheckpoint { param($name, $checkpoint) Checkpoint-VM -Name $name -SnapshotName $checkpoint }
    $global:LASTEXITCODE = 0
}
