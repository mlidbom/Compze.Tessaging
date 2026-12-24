function Set-TextFileContent {
    <#
    .SYNOPSIS
    Writes a text file's whole text, given with LF line endings, back with the line endings and byte order mark it had

    .DESCRIPTION
    The counterpart of Get-TextFileContent: CRLF where the file had CRLF, and a UTF-8 byte order mark where it had one.

    .PARAMETER Path
    The file, which exists.

    .PARAMETER Text
    Its new text, with LF line endings.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$Text
    )

    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $hadByteOrderMark = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $hadCrlf = [System.Text.Encoding]::UTF8.GetString($bytes).Contains("`r`n")
    $toWrite = if ($hadCrlf) { $Text.Replace("`n", "`r`n") } else { $Text }
    [System.IO.File]::WriteAllText($Path, $toWrite, [System.Text.UTF8Encoding]::new($hadByteOrderMark))
}
