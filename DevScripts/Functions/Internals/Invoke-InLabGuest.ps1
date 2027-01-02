function Invoke-InLabGuest {
    <#
    .SYNOPSIS
    Runs a script block in the lab machine's guest and returns what it returns

    .DESCRIPTION
    Runs it over PowerShell Direct: through Hyper-V's own channel from the Hyper-V host into the guest, so it also works
    while the guest has no network. It runs as the guest's account, elevated, in the guest's Windows PowerShell. An error
    in it stops it, and is thrown here.

    The guest must be up: C-VM-StartLabMachineFromBaseline waits until it is.

    .PARAMETER Machine
    The lab machine, as Get-LabMachine returns it.

    .PARAMETER ScriptBlock
    What to run in the guest. It sees none of this machine's variables: pass what it needs as -ArgumentList.

    .PARAMETER ArgumentList
    The script block's arguments, bound to its param(...) in order.

    .EXAMPLE
    Invoke-InLabGuest -Machine $machine { $env:COMPUTERNAME }
    #>
    param(
        [Parameter(Mandatory)]
        $Machine,

        [Parameter(Mandatory, Position = 0)]
        [scriptblock]$ScriptBlock,

        [object[]]$ArgumentList = @()
    )

    Invoke-OnHyperVHost -Machine $Machine -ArgumentList $Machine.Name, (Import-LabGuestCredential -Machine $Machine), "$ScriptBlock", $ArgumentList -ScriptBlock {
        param($virtualMachine, $guestCredential, $script, $arguments)
        Invoke-Command -VMName $virtualMachine -Credential $guestCredential -ErrorAction Stop -ArgumentList $script, $arguments -ScriptBlock {
            param($script, $arguments)
            $ErrorActionPreference = 'Stop'
            $ProgressPreference = 'SilentlyContinue'
            $arguments = @($arguments)
            & ([scriptblock]::Create($script)) @arguments
        }
    }
}
