function C-Wait-ForReleaseToFinishPublishing {
    <#
    .SYNOPSIS
    Waits for a release to reach the shared feed and create its GitHub releases

    .DESCRIPTION
    Follows a Publish run, .github/workflows/publish.yml, which C-Release starts. Returns as soon as its shared-feed and
    github-releases jobs have succeeded. Every package released then has its GitHub release and is available on the
    shared feed.

    Throws with the run's URL when a job it waits on fails or is skipped, or after 15 minutes. Throws after 3 minutes when
    GitHub hasn't started the run, which then has no jobs. Start the release again: on 2026-12-21 GitHub started two such
    runs about 40 minutes late, and the runs started after them at once. A late run finds the packages tagged by then, and
    ends without releasing anything. A run that waits for another Publish run to finish has no jobs either, but isn't late.

    It writes which run it follows, with its URL, at the start, and the reason when it fails, to the information stream,
    which *> captures, never to the output stream.

    .PARAMETER RunId
    The Publish run to follow. By default the latest.

    .EXAMPLE
    C-Wait-ForReleaseToFinishPublishing
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    param([ValidateRange(1, [long]::MaxValue)][long]$RunId)

    $ErrorActionPreference = 'Stop'
    $PSNativeCommandUseErrorActionPreference = $true
    $elapsed = [System.Diagnostics.Stopwatch]::StartNew()

    function Get-PublishRun {
        $run = Invoke-GitHubRead 'run', 'view', $RunId, '--repo', $script:GitHubRepository, '--json', 'workflowName,url,status,jobs,headSha,createdAt,startedAt' | ConvertFrom-Json
        if ($run.workflowName -cne 'Publish') { throw "$($run.url) is a '$($run.workflowName)' run. Expected Publish." }
        $run
    }

    # GitHub's status for a run that waits for another in its concurrency group is 'pending', not 'queued'.
    function Test-GitHubIsLateToStart($Run) {
        $Run.status -eq 'queued' -and -not $Run.jobs -and ([DateTimeOffset]::UtcNow - [DateTimeOffset]$Run.startedAt).TotalMinutes -ge 3
    }

    try {
        $whichRun = if ($RunId) { '' } else { ', the latest' }
        if (-not $RunId) {
            $latest = Invoke-GitHubRead 'run', 'list', '--repo', $script:GitHubRepository, '--workflow', 'publish.yml', '--event', 'workflow_dispatch', '--limit', '1', '--json', 'databaseId' | ConvertFrom-Json
            if (-not $latest) { throw "No release in $script:GitHubRepository." }
            $RunId = $latest[0].databaseId
        }

        $run = Get-PublishRun
        Write-Host "Following the Publish run of commit $($run.headSha), created $(([DateTimeOffset]$run.createdAt).ToLocalTime().ToString('yyyy-MM-dd HH:mm'))${whichRun}: $($run.url)"
        while ($true) {
            foreach ($job in $run.jobs) {
                if ($job.name -cin 'approved-commit', 'pack', 'shared-feed / publish', 'github-releases' -and
                    $job.status -eq 'completed' -and $job.conclusion -ne 'success') {
                    throw "$($job.name) ended with '$($job.conclusion)' in $($run.url)."
                }
            }
            $succeeded = @($run.jobs | Where-Object conclusion -EQ 'success' | ForEach-Object name)
            $pending = @('shared-feed / publish', 'github-releases' | Where-Object { $_ -cnotin $succeeded })
            if (-not $pending) { return }
            if ($run.status -eq 'completed') { throw "$($run.url) completed without success for $($pending -join ', ')." }
            if (Test-GitHubIsLateToStart $run) { throw "GitHub hasn't started $($run.url) in 3 minutes. Start the release again: C-Release -Commit $($run.headSha)" }
            if ($elapsed.Elapsed.TotalMinutes -ge 15) { throw "Timed out after 15 minutes waiting for $($pending -join ', ') in $($run.url)." }
            Start-Sleep -Seconds 10
            $run = Get-PublishRun
        }
    } catch {
        # A terminating error escapes a caller's *> redirection, reaching only the console, so the reason is written here too.
        Write-Host "Failed after waiting $($elapsed.Elapsed.ToString('mm\:ss')): $($_.Exception.Message)"
        throw
    }
}
