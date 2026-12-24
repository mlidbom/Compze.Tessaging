function Find-PreviousReleaseTag {
    <#
    .SYNOPSIS
    The last release before a commit: the release tag of the release that the commit comes after

    .DESCRIPTION
    Each release tags every package, <package>/v<version>, at its commit. This finds Compze.Tessaging's tag: the most
    recently created that the commit's history holds, leaving out a tag of the commit itself. So at a release's commit,
    before its release or after it, it is the release before; at a commit after a release, it is that release.

    .PARAMETER Commit
    The commit, or a name of it, such as a branch.

    .PARAMETER IncludeCommitTags
    Counts a tag of the commit itself: for what the working tree changes since the commit, which comes after the commit's
    release.

    .OUTPUTS
    The release tag; $null when no release is before the commit.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Commit,
        [switch]$IncludeCommitTags
    )

    $tags = @(git -C $script:RepositoryRoot tag --list 'Compze.Tessaging/v*' --merged $Commit --sort=-creatordate)
    if (-not $IncludeCommitTags) {
        $commitTags = @(git -C $script:RepositoryRoot tag --points-at $Commit)
        $tags = @($tags | Where-Object { $commitTags -notcontains $_ })
    }
    $tags | Select-Object -First 1
}
