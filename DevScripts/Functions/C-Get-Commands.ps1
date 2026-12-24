function C-Get-Commands {
    <#
    .SYNOPSIS
    Lists the C-* commands of Compze.Tessaging, with what each does

    .DESCRIPTION
    Lists every command load-development-commands.ps1 imports, with its synopsis. With -Syntax, each command's parameters
    too. Get-Help <command> -Full says all of it.

    .PARAMETER Syntax
    Shows each command's parameters in place of its name.

    .EXAMPLE
    C-Get-Commands

    .EXAMPLE
    C-Get-Commands -Syntax
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param([switch]$Syntax)

    # The module's exported commands: Get-Command -Module, run in the module as this is, would list its internal functions too.
    $commands = $MyInvocation.MyCommand.Module.ExportedCommands.Values | Where-Object Name -ne 'C-Get-Commands' | Sort-Object Name
    if ($Syntax) {
        $commands | ForEach-Object {
            [pscustomobject]@{
                Syntax   = ((Get-Command $_.Name -Syntax) -replace '\r?\n', ' ' -replace '\s+', ' ').Trim()
                Synopsis = (Get-Help $_.Name).Synopsis
            }
        } | Format-Table -Property Syntax, Synopsis -Wrap
    } else {
        $commands | ForEach-Object {
            [pscustomobject]@{
                Name     = $_.Name
                Synopsis = (Get-Help $_.Name).Synopsis
            }
        } | Format-Table -Property Name, Synopsis -Wrap
    }
}
