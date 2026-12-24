function C-Reload-Module {
    <#
    .SYNOPSIS
    Reloads this checkout's C-* commands, to pick up changes to them without restarting PowerShell

    .EXAMPLE
    C-Reload-Module
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param()

    Import-Module (Join-Path (Split-Path -Parent $PSScriptRoot) 'Compze.Tessaging.psm1') -DisableNameChecking -Force -Global
}
