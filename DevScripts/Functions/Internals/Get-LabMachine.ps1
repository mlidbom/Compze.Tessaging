function Get-LabMachine {
    <#
    .SYNOPSIS
    The lab machine: the Hyper-V virtual machine Compze's endpoints run in when they are tested across machines

    .DESCRIPTION
    Returns what the C-VM-* commands agree on about the lab machine, in one place so they cannot disagree. Paths are
    those on its Hyper-V host.

      - Name: its name in Hyper-V, the computer name of the Windows in it (its guest), and its name on the network.
      - HyperVHost: the other machine whose Hyper-V runs it, as the ComputerName and Credential that reach that machine
        over WinRM, or nothing when it runs on this machine's Hyper-V.
      - LabFolder, MachineFolder, GuestCredentialPath: the lab's folder, the folder of the machine's own files, and
        the credential of its guest's account.
      - BaselineCheckpoint: the checkpoint every run starts from.
      - Switch: the External virtual switch that makes it an ordinary computer on the home network. Each Hyper-V host has
        one with this name (dev_docs/across-machines-lab.md).

    The lab machine runs on this machine's Hyper-V, unless this machine's lab folder contains a hyper-v-host.json that
    names another machine, such as a workstation nobody works at, whose memory it then uses:

        { "ComputerName": "192.168.0.11", "CredentialFile": "C:\\Users\\<user>\\AppData\\Local\\CompzeVMLab\\threadripper-credential.xml" }

    ComputerName must be in this machine's WinRM TrustedHosts. CredentialFile is a PSCredential of an administrator of
    that machine, saved with Export-Clixml, and so encrypted with the DPAPI key of the user who saved it.

    C-VM-CreateLabMachine creates it. The lab's folder is outside the repository: the machine's disk is tens of gigabytes,
    and the credential is no one's to commit.

    .PARAMETER OnThisMachine
    The lab machine on this machine's Hyper-V, even when hyper-v-host.json names another machine.
    #>
    param([switch]$OnThisMachine)

    $labFolder = 'C:\CompzeVMLab'
    $hyperVHostConfiguration = Join-Path $labFolder 'hyper-v-host.json'
    $hyperVHost = if (-not $OnThisMachine -and (Test-Path -LiteralPath $hyperVHostConfiguration)) {
        $configuration = Get-Content -Raw -LiteralPath $hyperVHostConfiguration | ConvertFrom-Json
        [pscustomobject]@{ ComputerName = $configuration.ComputerName; Credential = Import-Clixml -LiteralPath $configuration.CredentialFile }
    }

    $name = if ($hyperVHost) { 'cz-vm-tr-1' } else { 'cz-vm-ws-1' }
    [pscustomobject]@{
        Name                = $name
        HyperVHost          = $hyperVHost
        LabFolder           = $labFolder
        MachineFolder       = Join-Path $labFolder "virtual-machines\$name"
        GuestCredentialPath = Join-Path $labFolder 'guest-credential.json'
        BaselineCheckpoint  = 'baseline'
        Switch              = 'Home network'
    }
}
