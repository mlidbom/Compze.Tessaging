function Wait-LabGuestIsUp {
    <#
    .SYNOPSIS
    Waits until the lab machine's guest is up: it responds over PowerShell Direct, and this machine reaches it over the home network

    .DESCRIPTION
    Neither holds while the guest boots. PowerShell Direct throws until Windows is far enough along, and the guest gets
    its address from the router's DHCP server some seconds after that. Whether this machine reaches it is tested with a
    connection to its file sharing, which Copy-FolderIntoLabGuest needs.
    The check retries every second after any error, since what a booting guest throws varies; at the
    timeout the last error is thrown, so a permanent rejection, such as an invalid credential, includes the reason.

    .PARAMETER Machine
    The lab machine, as Get-LabMachine returns it.

    .PARAMETER Timeout
    How long to wait before throwing.

    .PARAMETER BeforeItAcceptsConnections
    Wait only until the guest responds over PowerShell Direct: for the first boot of a lab machine that is being created,
    whose firewall doesn't let this machine in yet.
    #>
    param(
        [Parameter(Mandatory)]
        $Machine,

        [Parameter(Mandatory)]
        [timespan]$Timeout,

        [switch]$BeforeItAcceptsConnections
    )

    function Assert-ThisMachineReachesTheGuest {
        $address = Get-LabGuestAddress -Machine $Machine
        if (-not $address) { throw 'it responds over PowerShell Direct, but has no address on the home network' }
        $connection = [Net.Sockets.TcpClient]::new()
        try {
            if (-not $connection.ConnectAsync($address, 445).Wait(3000)) { throw "its file sharing at $address does not respond" }
        } finally {
            $connection.Dispose()
        }
    }

    $deadline = (Get-Date) + $Timeout
    while ($true) {
        try {
            Invoke-InLabGuest -Machine $Machine { }
            if (-not $BeforeItAcceptsConnections) { Assert-ThisMachineReachesTheGuest }
            return
        } catch {
            if ((Get-Date) -gt $deadline) {
                throw "The guest of '$($Machine.Name)' was not up within $([int]$Timeout.TotalSeconds) s: $($_.Exception.Message)"
            }
        }
        Start-Sleep -Seconds 1
    }
}
