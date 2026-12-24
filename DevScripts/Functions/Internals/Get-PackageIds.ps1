function Get-PackageIds {
    <#
    .SYNOPSIS
    The packages a release publishes: every project under src but those that aren't packable, such as the analyzers
    #>
    [CmdletBinding()]
    param()

    Get-ChildItem -Path (Join-Path $script:RepositoryRoot 'src' '*' '*.csproj') -File |
        Where-Object { (Get-Content -Raw -LiteralPath $_.FullName) -notmatch '<IsPackable>\s*false\s*</IsPackable>' } |
        ForEach-Object BaseName |
        Sort-Object
}
