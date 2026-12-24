function Start-WorkflowRun {
    <#
    .SYNOPSIS
    Starts a run of a workflow on a pushed branch, and returns its id once GitHub says it runs the commit pushed on the branch

    .PARAMETER Workflow
    The workflow's file in .github/workflows, such as ci.yml.

    .PARAMETER Branch
    The pushed branch.

    .PARAMETER Commit
    The commit pushed on it, which the run must run on.

    .PARAMETER Inputs
    The workflow's inputs, each name with its value, such as @{ commit = '<full SHA>' }.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Workflow,
        [Parameter(Mandatory)][string]$Branch,
        [Parameter(Mandatory)][string]$Commit,
        [hashtable]$Inputs = @{}
    )

    $inputArguments = foreach ($workflowInput in $Inputs.GetEnumerator()) { '-f'; "$($workflowInput.Key)=$($workflowInput.Value)" }
    $dispatch = gh workflow run $Workflow --repo $script:GitHubRepository --ref $Branch @inputArguments
    $url = $dispatch | Where-Object { $_ -cmatch "^https://github\.com/$([regex]::Escape($script:GitHubRepository))/actions/runs/[0-9]+$" }
    if (-not $url) { throw "GitHub accepted the dispatch of $Workflow on $Branch but gh returned no run URL. Output: $dispatch" }
    $runId = [long]([uri]$url).Segments[-1]

    # The run's commit, once GitHub serves the run: it may answer 404 for a moment after the dispatch.
    $PSNativeCommandUseErrorActionPreference = $false
    $elapsed = [System.Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $runCommit = gh api "repos/$script:GitHubRepository/actions/runs/$runId" --jq '.head_sha' 2>&1
        if ($LASTEXITCODE -eq 0) { break }
        if ("$runCommit" -notmatch '\bHTTP 404\b') { throw "Could not read ${url}: $runCommit" }
        if ($elapsed.Elapsed.TotalMinutes -ge 2) { throw "$url did not appear within two minutes. $runCommit" }
        Start-Sleep -Seconds 3
    }
    if ($runCommit -ne $Commit) { throw "$url started on $runCommit. Expected $Commit on $Branch." }
    $runId
}
