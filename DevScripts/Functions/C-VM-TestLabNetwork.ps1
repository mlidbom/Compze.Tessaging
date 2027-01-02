function C-VM-TestLabNetwork {
    <#
    .SYNOPSIS
    Tests connectivity between this machine and the guest and from both to the internet, and reports the results

    .DESCRIPTION
    Reports success and duration or the reason for failure for each check.

      This machine connects to the guest    Over TCP, to a port that the guest's Windows picked and already listens at,
                                            as the lab endpoint does. The guest's firewall lets it in through the rule
                                            C-VM-CreateLabMachine adds.
      The guest connects to this machine    Over TCP, to a port this command listens at for this. A registry server on
                                            this machine needs it. This machine's firewall lets it in through its rule for
                                            the program that listens: PowerShell here, and dotnet for the registry server.
                                            Without such a rule the connection attempt gets no response.
      This machine downloads the file       From the internet, for the guest's download to be compared with.
      The guest downloads the file          The same file, right after. Where the guest fails and this machine succeeds,
                                            the guest has lost its way out through the virtual switch. Where both fail,
                                            the internet, or the file's site, is what cannot be reached.

    The guest must be up (C-VM-StartLabMachineFromBaseline). Neither machine stores the downloaded file.

    .PARAMETER FileToDownload
    The address of the file both sides download.

    .PARAMETER OnThisMachine
    Use the lab machine on this machine's Hyper-V, even when the lab's folder names another machine's (Get-LabMachine).

    .EXAMPLE
    C-VM-TestLabNetwork

    Tried                              Worked How
    -----                              ------ ---
    This machine connects to the guest   True connected to 192.168.0.57 in 2 ms
    The guest connects to this machine   True connected to 192.168.0.3 in 15 ms
    This machine downloads the file      True 76676 bytes in 0.7 s
    The guest downloads the file         True 76676 bytes in 0.6 s
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param(
        [string]$FileToDownload = 'https://dot.net/v1/dotnet-install.ps1',
        [switch]$OnThisMachine
    )

    $ErrorActionPreference = 'Stop'
    $machine = Get-LabMachine -OnThisMachine:$OnThisMachine
    $guestAddress = Get-LabGuestAddress -Machine $machine
    if (-not $guestAddress) {
        Write-CommandFailure -Command $PSCmdlet -Message "The guest of '$($machine.Name)' has no address on the home network. Is it up? C-VM-StartLabMachineFromBaseline starts it."
        return
    }

    function Write-WhatWasTried([string]$tried, $outcome) { [pscustomobject]@{ Tried = $tried; Worked = [bool]$outcome.Worked; How = [string]$outcome.How } }

    # The two script blocks below run on whichever side connects or downloads: here, and in the guest's Windows PowerShell.
    $connect = {
        param($address, $port)
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $client = [Net.Sockets.TcpClient]::new()
        try {
            if ($client.ConnectAsync($address, $port).Wait(5000)) { [pscustomobject]@{ Worked = $true; How = "connected to $address in $($watch.ElapsedMilliseconds) ms" } }
            else { [pscustomobject]@{ Worked = $false; How = "no response from $address in 5 s" } }
        } catch {
            [pscustomobject]@{ Worked = $false; How = $_.Exception.GetBaseException().Message }
        } finally {
            $client.Dispose()
        }
    }

    # curl is part of Windows. It writes the status, the size, the time and its own error message, bars between them.
    $download = {
        param($file)
        $status, $bytes, $seconds, $curlsError = (& curl.exe --silent --location --output NUL --max-time 30 --write-out '%{http_code}|%{size_download}|%{time_total}|%{errormsg}' $file) -split '\|', 4
        $took = "$([math]::Round([double]::Parse($seconds, [Globalization.CultureInfo]::InvariantCulture), 1)) s"
        if ($LASTEXITCODE -ne 0) { [pscustomobject]@{ Worked = $false; How = "failed after ${took}: $curlsError" } }
        elseif ($status -ne '200') { [pscustomobject]@{ Worked = $false; How = "the site responded with $status after $took" } }
        else { [pscustomobject]@{ Worked = $true; How = "$bytes bytes in $took" } }
    }

    # Windows itself always listens at some ports that it picked as it started, for remote procedure calls. No firewall
    # rule names them, so a connection to one shows that the lab endpoint's port is reached too.
    function Test-ThisMachineConnectsToGuest {
        $port = Invoke-InLabGuest -Machine $machine {
            $firstPortWindowsPicks = (Get-NetTCPSetting -SettingName Internet).DynamicPortRangeStartPort
            Get-NetTCPConnection -State Listen -LocalAddress 0.0.0.0 | Where-Object LocalPort -ge $firstPortWindowsPicks | Select-Object -First 1 -ExpandProperty LocalPort
        }
        if (-not $port) { throw 'The guest listens at no port that its Windows picked.' }
        & $connect $guestAddress $port
    }

    function Test-GuestConnectsToThisMachine {
        $ownAddress = Get-AddressTheLabGuestReachesThisMachineAt -GuestAddress $guestAddress
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Parse($ownAddress), 0)
        $listener.Start()
        try {
            Invoke-InLabGuest -Machine $machine -ScriptBlock $connect -ArgumentList $ownAddress, $listener.LocalEndpoint.Port
        } finally {
            $listener.Stop()
        }
    }

    Write-WhatWasTried 'This machine connects to the guest' (Test-ThisMachineConnectsToGuest)
    Write-WhatWasTried 'The guest connects to this machine' (Test-GuestConnectsToThisMachine)
    Write-WhatWasTried 'This machine downloads the file' (& $download $FileToDownload)
    Write-WhatWasTried 'The guest downloads the file' (Invoke-InLabGuest -Machine $machine -ScriptBlock $download -ArgumentList $FileToDownload)
    $global:LASTEXITCODE = 0
}
