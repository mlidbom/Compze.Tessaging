function Get-TextFileContent {
    <#
    .SYNOPSIS
    A text file's whole text, with its line endings as LF, for Set-TextFileContent to write back as the file had it

    .DESCRIPTION
    The repository keeps text with LF, as .gitattributes says, but a checkout's files may have CRLF. Reading them as LF lets
    a command's patterns match across lines with `n; Set-TextFileContent writes the file back with the line endings and the
    byte order mark it had.

    .PARAMETER Path
    The file.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)

    [System.IO.File]::ReadAllText($Path).Replace("`r`n", "`n")
}
