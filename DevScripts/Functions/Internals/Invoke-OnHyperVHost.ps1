function Invoke-OnHyperVHost {
    <#
    .SYNOPSIS
    Runs a script block on the lab machine's Hyper-V host, and returns what it returns

    .DESCRIPTION
    For what only the Hyper-V host can do: the operations of Hyper-V itself, such as starting and pausing the lab machine.
    When that host is another machine, the script block runs there over WinRM, in Windows PowerShell, as an administrator.
    An error in it stops it, and is thrown here.

    The connection to the other machine is kept for the next call: without it, each call takes about a second longer.

    .PARAMETER Machine
    The lab machine, as Get-LabMachine returns it.

    .PARAMETER ScriptBlock
    What to run. It sees none of this machine's variables: pass what it needs as -ArgumentList.

    .PARAMETER ArgumentList
    The script block's arguments, bound to its param(...) in order.

    .EXAMPLE
    Invoke-OnHyperVHost -Machine $machine -ArgumentList $machine.Name { param($name) Suspend-VM -Name $name }
    #>
    param(
        [Parameter(Mandatory)]
        $Machine,

        [Parameter(Mandatory, Position = 0)]
        [scriptblock]$ScriptBlock,

        [object[]]$ArgumentList = @()
    )

    function Get-SessionOnTheOtherMachine {
        if ($script:SessionOnTheHyperVHost.State -ne 'Opened') {
            $script:SessionOnTheHyperVHost = New-PSSession -ComputerName $Machine.HyperVHost.ComputerName -Credential $Machine.HyperVHost.Credential -ErrorAction Stop
        }
        $script:SessionOnTheHyperVHost
    }

    $where = if ($Machine.HyperVHost) { @{ Session = Get-SessionOnTheOtherMachine } } else { @{} }
    Invoke-Command @where -ErrorAction Stop -ArgumentList "$ScriptBlock", $ArgumentList -ScriptBlock {
        param($script, $arguments)
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        $arguments = @($arguments)
        & ([scriptblock]::Create($script)) @arguments
    }
}
