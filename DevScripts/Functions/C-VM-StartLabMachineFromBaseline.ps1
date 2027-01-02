function C-VM-StartLabMachineFromBaseline {
    <#
    .SYNOPSIS
    Starts the lab machine from its baseline checkpoint, and waits until its guest is up

    .DESCRIPTION
    Restores the 'baseline' checkpoint C-VM-CreateLabMachine took, of the prepared guest shut down, boots it, and waits
    until the guest responds over PowerShell Direct and this machine reaches it over the home network. A lab machine that
    runs is turned off first, and whatever was in its guest is discarded: every run starts from the same guest.

    .PARAMETER GuestClockAheadByMinutes
    Sets the guest's clock this many minutes ahead of this machine's, or behind it when negative, for testing Compze
    between machines whose clocks disagree. The guest's clock then stays apart: neither Hyper-V nor the guest's Windows
    sets it back. Without the parameter the guest's clock follows its Hyper-V host's, as a Hyper-V guest's does.

    .PARAMETER OnThisMachine
    Use the lab machine on this machine's Hyper-V, even when the lab's folder names another machine's (Get-LabMachine).

    .EXAMPLE
    C-VM-StartLabMachineFromBaseline

    .EXAMPLE
    C-VM-StartLabMachineFromBaseline -GuestClockAheadByMinutes 10
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param(
        [int]$GuestClockAheadByMinutes,
        [switch]$OnThisMachine
    )

    $ErrorActionPreference = 'Stop'
    $machine = Get-LabMachine -OnThisMachine:$OnThisMachine

    # Hyper-V sets a guest's clock by its host's through the integration service 'Time Synchronization'. A checkpoint
    # holds the machine's settings too, so each start says whether the service runs.
    function Start-FromBaseline {
        $guestClockFollowsTheHosts = $GuestClockAheadByMinutes -eq 0
        Invoke-OnHyperVHost -Machine $machine -ArgumentList $machine.Name, $machine.BaselineCheckpoint, $guestClockFollowsTheHosts -ScriptBlock {
            param($name, $baselineCheckpoint, $guestClockFollowsTheHosts)
            if ((Get-VM -Name $name).State -ne 'Off') { Stop-VM -Name $name -TurnOff -Force }
            Restore-VMSnapshot -VMName $name -Name $baselineCheckpoint -Confirm:$false
            if ($guestClockFollowsTheHosts) { Enable-VMIntegrationService -VMName $name -Name 'Time Synchronization' }
            else { Disable-VMIntegrationService -VMName $name -Name 'Time Synchronization' }
            Start-VM -Name $name
        }
    }

    # The guest's Windows would set its clock by the internet's: its time service is stopped first. What the guest's
    # clock then shows is compared with this machine's, since a clock that was set back unnoticed would make a run prove
    # nothing.
    function Set-GuestClockAhead {
        Invoke-InLabGuest -Machine $machine -ArgumentList $GuestClockAheadByMinutes -ScriptBlock {
            param($minutes)
            Stop-Service w32time -Force
            Set-Service w32time -StartupType Disabled
            Set-Date -Adjust ([timespan]::FromMinutes($minutes)) | Out-Null
        }
        $minutesAhead = ((Invoke-InLabGuest -Machine $machine { [DateTime]::UtcNow }) - [DateTime]::UtcNow).TotalMinutes
        if ([math]::Abs($minutesAhead - $GuestClockAheadByMinutes) -gt 0.5) {
            throw "The guest's clock should be $GuestClockAheadByMinutes minutes ahead of this machine's. It is $([math]::Round($minutesAhead, 1))."
        }
    }

    Start-FromBaseline
    Wait-LabGuestIsUp -Machine $machine -Timeout ([timespan]::FromMinutes(5))
    if ($GuestClockAheadByMinutes -ne 0) { Set-GuestClockAhead }
    $global:LASTEXITCODE = 0
}
