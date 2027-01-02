function Get-LabGuestAddress {
    <#
    .SYNOPSIS
    The IPv4 address the lab machine's guest has on the home network now, or nothing when it has none

    .DESCRIPTION
    The router's DHCP server assigns the address when the guest boots, so it can be another one after each start. Hyper-V
    reads it from the running guest. The guest's name isn't used: Windows often fails to resolve the name of a virtual
    machine that isn't in its hosts file (about one lookup in four, measured with Deskmancer's on 2027-01-02).

    .PARAMETER Machine
    The lab machine, as Get-LabMachine returns it.
    #>
    param([Parameter(Mandatory)]$Machine)

    $addresses = Invoke-OnHyperVHost -Machine $Machine -ArgumentList $Machine.Name { param($name) (Get-VMNetworkAdapter -VMName $name).IPAddresses }
    $addresses | Where-Object { $_ -match '^\d+(\.\d+){3}$' -and $_ -notlike '169.254.*' } | Select-Object -First 1
}
