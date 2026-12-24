function C-SimulateRelease {
    <#
    .SYNOPSIS
    Packs every package and checks the release as publishing will, publishing nothing, and shows the release's notes

    .DESCRIPTION
    Does what the pack job of .github/workflows/publish.yml does: packs every package in Release, then runs
    .github/scripts/check_the_release.py on them. Each must be at the version in CompzeVersion.props, have release notes for
    it, and require the repository's other packages at exactly that version. Any remaining "## Unreleased" section stops the
    release, and so does a version that a release has tagged already.

    The packed packages are left in artifacts/packed. A new release goes in artifacts/release.

    .PARAMETER NoBuild
    Packs what the last Release build built, without building.

    .PARAMETER MaxCpuCount
    How many MSBuild nodes dotnet pack uses, as C-Build's -MaxCpuCount.

    .EXAMPLE
    C-SimulateRelease
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidGlobalVars', '')]
    param(
        [switch]$NoBuild,
        [ValidateRange(1, [int]::MaxValue)][int]$MaxCpuCount = $script:DefaultMaxCpuCount
    )

    $artifactsFolder = Join-Path $script:RepositoryRoot 'artifacts'
    $packedFolder = Join-Path $artifactsFolder 'packed'
    $releaseFolder = Join-Path $artifactsFolder 'release'
    foreach ($folder in $packedFolder, $releaseFolder) {
        if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
    }

    dotnet pack $script:SolutionPath --configuration Release --output $packedFolder (Get-ArgumentsThatKeepABuildToItsShareOfTheMachine -MaxCpuCount $MaxCpuCount) @(if ($NoBuild) { '--no-build' })
    if ($LASTEXITCODE -ne 0) {
        Write-CommandFailure -Command $PSCmdlet -Message 'Packing failed.'
        return
    }

    $python = Get-PythonCommand
    $PSNativeCommandUseErrorActionPreference = $false
    & $python (Join-Path (Join-Path (Join-Path $script:RepositoryRoot '.github') 'scripts') 'check_the_release.py') $packedFolder $releaseFolder
    if ($LASTEXITCODE -ne 0) {
        Write-CommandFailure -Command $PSCmdlet -Message 'The release would stop at the check above.'
        return
    }

    $symbolsAndNotesFolder = Join-Path $releaseFolder 'symbols-and-notes'
    foreach ($githubRelease in Get-Content -Raw -LiteralPath (Join-Path $symbolsAndNotesFolder 'release.json') | ConvertFrom-Json) {
        Write-Host "`n=== The release notes of $($githubRelease.title) ===" -ForegroundColor Cyan
        Get-Content -LiteralPath (Join-Path $symbolsAndNotesFolder $githubRelease.notes) | ForEach-Object { Write-Host $_ }
    }
    $global:LASTEXITCODE = 0
}
