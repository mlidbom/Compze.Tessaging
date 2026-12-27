function C-Clean {
    <#
    .SYNOPSIS
    Cleans the whole solution deeply: dotnet clean, then every obj folder deleted

    .DESCRIPTION
    Runs dotnet clean on Compze.Tessaging.slnx, which runs MSBuild on every project, with the MSBuild nodes and priority
    C-Build builds with, and then deletes the obj folder of every project under src and test, so that the next build
    restores and compiles every project from scratch.

    .PARAMETER Configuration
    The configuration whose outputs dotnet clean deletes: Debug, the default, or Release. The obj folders go whatever it is.

    .PARAMETER MaxCpuCount
    How many MSBuild nodes dotnet clean uses, as C-Build's -MaxCpuCount: by default 8, or one for each logical processor on
    a machine with fewer.

    .EXAMPLE
    C-Clean
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param(
        [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
        [ValidateRange(1, [int]::MaxValue)][int]$MaxCpuCount = $script:DefaultMaxCpuCount
    )

    dotnet clean $script:SolutionPath --configuration $Configuration (Get-ArgumentsThatKeepABuildToItsShareOfTheMachine -MaxCpuCount $MaxCpuCount) | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Warning 'dotnet clean reported errors. The obj folders are deleted anyway.'
    }

    foreach ($sourceFolder in 'src', 'test', 'website') {
        Get-ChildItem -Path (Join-Path $script:RepositoryRoot $sourceFolder) -Directory |
            ForEach-Object { Join-Path $_.FullName 'obj' } |
            Where-Object { Test-Path -LiteralPath $_ } |
            ForEach-Object { Remove-Item -LiteralPath $_ -Recurse -Force }
    }
}
