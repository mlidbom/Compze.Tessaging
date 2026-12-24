function Get-WarningsInCiBuilds {
    <#
    .SYNOPSIS
    Writes how many warnings the C-Builds of a CI run's jobs counted in every project, and each warning once; returns how many

    .DESCRIPTION
    Read from each job's log: C-Build ends with "Warnings in all <n> projects: <count>, ...", and MSBuild writes each
    warning the build reported. A warning is written with the path of the job's checkout left out, which differs between
    Linux and Windows runners, and with forward slashes, so that the same warning reads the same from every job. Throws
    when a job that built has no such line, or one that leaves projects out: the warnings would go unseen.

    .PARAMETER Jobs
    The run's jobs, as gh run view --json jobs gives them.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][object[]]$Jobs)

    $warnings = [System.Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
    $builds = 0
    $warningsCounted = 0
    foreach ($job in $Jobs) {
        $log = Invoke-GitHubRead 'api', '--allow-escape-sequences', "repos/$script:GitHubRepository/actions/jobs/$($job.databaseId)/logs"
        foreach ($line in $log -split "`r?`n") {
            $text = $line -replace '^\d{4}-\d\d-\d\dT[\d:.]+Z ', ''
            if ($text -match '^Warnings in the \d+ projects whose warnings are known:') {
                throw "The build of '$($job.name)' left out projects whose warnings are unknown: $text"
            } elseif ($text -match '^Warnings in all \d+ projects: (\d+),') {
                $builds++
                $warningsCounted += [int]$Matches[1]
            } elseif ($text -match ': warning [A-Z]+\d+: ') {
                $null = $warnings.Add((($text.Trim() -replace '(/home/runner/work|[A-Za-z]:\\a)[/\\][^/\\]+[/\\][^/\\]+[/\\]', '') -replace '\\', '/'))
            }
        }
    }
    if ($builds -eq 0) { throw "No job's log has C-Build's count of the warnings in every project, so the warnings can't be checked." }
    if ($warningsCounted -eq 0) {
        Write-Host "The $builds builds of CI found no warnings in any project."
    } else {
        Write-Host "The $builds builds of CI found $warningsCounted warnings, these $($warnings.Count) distinct:"
        foreach ($warning in $warnings) { Write-Host "  $warning" }
    }
    $warningsCounted
}
