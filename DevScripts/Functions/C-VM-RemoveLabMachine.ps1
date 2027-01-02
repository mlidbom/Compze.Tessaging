function C-VM-RemoveLabMachine {
    <#
    .SYNOPSIS
    Removes the lab machine: the virtual machine, its checkpoints and its disk

    .DESCRIPTION
    Turns the lab machine off if it runs, removes it from Hyper-V and deletes its folder. Whatever is in its guest is
    lost; C-VM-CreateLabMachine makes a new one. The lab's folder and the guest credential in it stay.

    Prompts for confirmation before removal. Pass -Confirm:$false to skip the prompt.

    .PARAMETER OnThisMachine
    Remove the lab machine on this machine's Hyper-V, even when the lab's folder names another machine's (Get-LabMachine).

    .EXAMPLE
    C-VM-RemoveLabMachine -Confirm:$false
    #>
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param(
        [switch]$OnThisMachine
    )

    $ErrorActionPreference = 'Stop'
    $machine = Get-LabMachine -OnThisMachine:$OnThisMachine
    $whichMachine = if ($machine.HyperVHost) { "$($machine.Name) on $($machine.HyperVHost.ComputerName)" } else { $machine.Name }
    if (-not $PSCmdlet.ShouldProcess($whichMachine, 'Remove the virtual machine, its checkpoints and its disk')) { return }

    Invoke-OnHyperVHost -Machine $machine -ArgumentList $machine.Name, $machine.MachineFolder -ScriptBlock {
        param($name, $machineFolder)
        $virtualMachine = Get-VM | Where-Object Name -eq $name
        if ($virtualMachine) {
            if ($virtualMachine.State -ne 'Off') { Stop-VM -VM $virtualMachine -TurnOff -Force }
            Remove-VM -VM $virtualMachine -Force
        }
        if (Test-Path $machineFolder) { Remove-Item $machineFolder -Recurse -Force }
    }
    $global:LASTEXITCODE = 0
}
