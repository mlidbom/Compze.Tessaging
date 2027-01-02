function Copy-FolderIntoLabGuest {
    <#
    .SYNOPSIS
    Makes a folder in the lab machine's guest match a folder on this machine, copying only the files that differ

    .DESCRIPTION
    robocopy does it, over the guest's C$ share. Files in the guest's folder that this machine's folder doesn't have are
    deleted.

    .PARAMETER Machine
    The lab machine, as Get-LabMachine returns it.

    .PARAMETER Folder
    The folder on this machine.

    .PARAMETER GuestFolder
    The folder on the guest's C: that is made to match it.
    #>
    param(
        [Parameter(Mandatory)]
        $Machine,

        [Parameter(Mandatory)]
        [string]$Folder,

        [Parameter(Mandatory)]
        [ValidatePattern('^C:\\')]
        [string]$GuestFolder
    )

    $guestCredential = Import-LabGuestCredential -Machine $Machine
    $accountOfTheGuest = [pscredential]::new("$($Machine.Name)\$($guestCredential.UserName)", $guestCredential.Password)
    $guestDisk = '\\{0}\C$' -f (Get-LabGuestAddress -Machine $Machine)
    # The drive is never used by name: while it exists, this user's programs are signed in to the share, robocopy among them.
    New-PSDrive -Name LabGuestDisk -PSProvider FileSystem -Root $guestDisk -Credential $accountOfTheGuest -ErrorAction Stop | Out-Null
    try {
        $destination = Join-Path $guestDisk $GuestFolder.Substring(3)
        $output = & robocopy $Folder $destination /MIR /XJ /MT:16 /R:2 /W:2 /NP /NJH /NJS /NFL /NDL
        if ($LASTEXITCODE -ge 8) { throw "robocopy could not make $destination match $Folder (exit $LASTEXITCODE):`n$($output -join "`n")" }
        $global:LASTEXITCODE = 0 # robocopy's 1 to 7 mean that it copied or deleted files, and must not read as a failure
    } finally {
        Remove-PSDrive LabGuestDisk
    }
}
