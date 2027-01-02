function Get-AddressTheLabGuestReachesThisMachineAt {
    <#
    .SYNOPSIS
    The IPv4 address of this machine on the network that the lab machine's guest is on

    .DESCRIPTION
    The address the guest connects to for what this machine serves, such as the lab's registry server: the one Windows
    sends from when it sends to the guest.

    .PARAMETER GuestAddress
    The guest's address, as Get-LabGuestAddress returns it.
    #>
    param([Parameter(Mandatory)][string]$GuestAddress)

    (Find-NetRoute -RemoteIPAddress $GuestAddress | Select-Object -First 1).IPAddress
}
