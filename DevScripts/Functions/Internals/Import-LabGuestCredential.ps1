function Import-LabGuestCredential {
    <#
    .SYNOPSIS
    The credential of the lab machine's guest account

    .DESCRIPTION
    Read on the Hyper-V host, where C-VM-CreateLabMachine copied it to, as JSON that holds the account and a password
    encrypted with that host's DPAPI machine key. See "Saving the source guest credential" in
    dev_docs/across-machines-lab.md.

    The machine's key, not a user's, as Export-Clixml would use: a WinRM session on the Hyper-V host can't use a user's
    DPAPI key until that user has signed in at the host. Until 2026-12-11 every C-VM-* command failed after each restart
    of threadripper, such as Windows Update's, until Magnus signed in there. The cost: any program on that host can read
    the guest's password. The guest is a throwaway test machine, with a local account.

    .PARAMETER Machine
    The lab machine, as Get-LabMachine returns it.
    #>
    param([Parameter(Mandatory)]$Machine)

    Invoke-OnHyperVHost -Machine $Machine -ArgumentList $Machine.GuestCredentialPath -ScriptBlock {
        param($credentialPath)
        if (-not (Test-Path -LiteralPath $credentialPath)) {
            throw "The lab guest's credential is missing on $env:COMPUTERNAME. Copy the source guest credential used by C-VM-CreateLabMachine (by default C:\CompzeVMLab\source-guest-credential.json on that machine) to $credentialPath."
        }
        Add-Type -AssemblyName System.Security
        $saved = Get-Content -Raw -LiteralPath $credentialPath | ConvertFrom-Json
        $passwordBytes = [Security.Cryptography.ProtectedData]::Unprotect([Convert]::FromBase64String($saved.PasswordEncryptedForThisMachine), $null, [Security.Cryptography.DataProtectionScope]::LocalMachine)
        New-Object pscredential $saved.UserName, (ConvertTo-SecureString ([Text.Encoding]::UTF8.GetString($passwordBytes)) -AsPlainText -Force)
    }
}
