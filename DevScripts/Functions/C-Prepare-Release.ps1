function C-Prepare-Release {
    <#
    .SYNOPSIS
    Prepares the next release of every package: raises their one version, and names the changelogs' sections for it

    .DESCRIPTION
    Run on the work branch after its last merge of main. A release publishes every package, at the one version that
    CompzeVersion.props sets.

    The new version must exceed main's version and every release tag. The next minor and patch versions keep main's
    prerelease label.

    In each package's CHANGELOG.md, the top "## Unreleased" section becomes "## <version>", keeping its notes. Where there
    are no notes, it writes that the package has no changes of its own. It refuses when no package has notes: a release
    says what it changes.

    Running it again renames the sections prepared above main's version, keeping the notes. It returns each package, the
    version on main, the new version, whether the package has notes of its own, and its changelog.

    Review the changelogs, and then run C-SimulateRelease, which checks the release as publishing will.

    .PARAMETER Patch
    Raise the patch version for fixes alone. By default the minor version rises and the patch resets to zero.

    .PARAMETER Version
    Set an explicit release version, including any prerelease label.

    .EXAMPLE
    C-Prepare-Release

    .EXAMPLE
    C-Prepare-Release -Patch

    .EXAMPLE
    C-Prepare-Release -Version 1.0.0-beta.1
    #>
    [CmdletBinding(DefaultParameterSetName = 'Raise')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param(
        [Parameter(ParameterSetName = 'Raise')][switch]$Patch,
        [Parameter(ParameterSetName = 'Explicit', Mandatory)][semver]$Version
    )

    $ErrorActionPreference = 'Stop'
    $PSNativeCommandUseErrorActionPreference = $true

    $noChangesOfItsOwn = '- No changes of its own: every release publishes all the packages of Compze.Tessaging''s repository.'

    function Read-Version([string]$VersionFileText) {
        $versions = $versionElement.Matches($VersionFileText)
        if ($versions.Count -ne 1) { throw "Expected one <Version> in CompzeVersion.props. Found $($versions.Count)." }
        [semver]$versions[0].Groups['version'].Value
    }

    function Get-RaisedVersion([semver]$From) {
        $label = if ($From.PreReleaseLabel) { "-$($From.PreReleaseLabel)" }
        if ($Patch) { [semver]"$($From.Major).$($From.Minor).$($From.Patch + 1)$label" }
        else { [semver]"$($From.Major).$($From.Minor + 1).0$label" }
    }

    function Get-NewestReleasedVersion {
        git -C $script:RepositoryRoot tag --list '*/v*' |
            Where-Object { ($_ -split '/v')[0] -cin $packages } |
            ForEach-Object {
                $released = $null
                if ([semver]::TryParse(($_ -split '/v')[1], [ref]$released)) { $released }
            } |
            Sort-Object |
            Select-Object -Last 1
    }

    function Test-PendingSection([string]$Heading) {
        if ($Heading -eq 'Unreleased') { return $true }
        $preparedVersion = $null
        [semver]::TryParse($Heading, [ref]$preparedVersion) -and $preparedVersion -gt $versionBeforeThisRelease
    }

    # The changelog's text with the new version's section at its top, and whether that has notes of the package's own.
    function Get-PreparedChangelog([string]$Path) {
        $text = Get-TextFileContent -Path $Path
        $sections = [regex]::Matches($text, '(?m)^##[ \t]+(?<heading>.+?)[ \t]*$')
        if ($sections.Count -eq 0) { throw "$Path has no section." }
        if ($sections | Select-Object -Skip 1 | Where-Object { Test-PendingSection $_.Groups['heading'].Value }) {
            throw "Combine all notes for $Version in one ## Unreleased section at the top of $Path."
        }

        $first = $sections[0]
        $firstIsPending = Test-PendingSection $first.Groups['heading'].Value
        $notes = if ($firstIsPending) {
            $notesStart = $first.Index + $first.Length
            $end = if ($sections.Count -gt 1) { $sections[1].Index } else { $text.Length }
            $text.Substring($notesStart, $end - $notesStart).Trim()
        }
        $olderSections = if (-not $firstIsPending) { $text.Substring($first.Index) } elseif ($sections.Count -gt 1) { $text.Substring($sections[1].Index) }
        $hasNotes = $notes -and $notes -cne $noChangesOfItsOwn
        [pscustomobject]@{
            Text     = "$($text.Substring(0, $first.Index))## $Version`n`n$($hasNotes ? $notes : $noChangesOfItsOwn)`n$($olderSections ? "`n$olderSections" : '')"
            HasNotes = [bool]$hasNotes
        }
    }

    git -C $script:RepositoryRoot fetch --quiet --tags origin main
    if ((git -C $script:RepositoryRoot merge-base origin/main HEAD) -ne (git -C $script:RepositoryRoot rev-parse origin/main)) {
        throw 'Merge origin/main before preparing the release. The checkout lacks commits from main.'
    }

    $packages = @(Get-PackageIds)
    $versionFile = Join-Path $script:RepositoryRoot 'CompzeVersion.props'
    $versionElement = [regex]'<Version>(?<version>[^<]+)</Version>'
    $mainVersion = Read-Version ((git -C $script:RepositoryRoot show origin/main:CompzeVersion.props) -join "`n")
    $versionBeforeThisRelease = $mainVersion, (Get-NewestReleasedVersion) | Where-Object { $_ } | Sort-Object | Select-Object -Last 1

    if (-not $Version) { $Version = Get-RaisedVersion $mainVersion }
    if ($Version.BuildLabel) { throw "NuGet drops build metadata. Choose a version without +$($Version.BuildLabel)." }
    if ($Version -le $versionBeforeThisRelease) { throw "$Version must be above $versionBeforeThisRelease, the higher of main's version and the latest release's." }

    # Prepare every edit before writing anything so a refusal leaves the checkout unchanged.
    $versionFileText = Get-TextFileContent -Path $versionFile
    $null = Read-Version $versionFileText
    $preparations = foreach ($package in $packages) {
        $changelog = Join-Path $script:RepositoryRoot 'src' $package 'CHANGELOG.md'
        $prepared = Get-PreparedChangelog $changelog
        [pscustomobject]@{
            Package   = $package
            From      = "$mainVersion"
            To        = "$Version"
            HasNotes  = $prepared.HasNotes
            Changelog = $changelog
            Text      = $prepared.Text
        }
    }
    if (-not ($preparations | Where-Object HasNotes)) {
        throw 'No package has notes under ## Unreleased in its CHANGELOG.md. Say what the release changes first.'
    }

    Set-TextFileContent -Path $versionFile -Text ($versionElement.Replace($versionFileText, "<Version>$Version</Version>"))
    foreach ($preparation in $preparations) {
        Set-TextFileContent -Path $preparation.Changelog -Text $preparation.Text
    }
    $preparations | Select-Object Package, From, To, HasNotes, Changelog
}
