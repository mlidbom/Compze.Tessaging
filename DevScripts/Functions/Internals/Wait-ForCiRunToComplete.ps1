function Wait-ForCiRunToComplete {
    <#
    .SYNOPSIS
    Waits, quietly, until a GitHub Actions run of this repository has completed

    .DESCRIPTION
    gh run watch ends with an error when one of the many API calls it makes fails, such as on an HTTP 502 from GitHub,
    while the run goes on. So the watch is repeated until the run itself says it has completed. Throws after 20 failed
    reads in a row.

    .PARAMETER RunId
    The run.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][long]$RunId)

    $PSNativeCommandUseErrorActionPreference = $false
    $failedReadsInARow = 0
    while ($true) {
        gh run watch $RunId --repo $script:GitHubRepository --compact --interval 15 *> $null
        $status = gh run view $RunId --repo $script:GitHubRepository --json status --jq '.status' 2>&1
        if ($LASTEXITCODE -ne 0) {
            if (++$failedReadsInARow -ge 20) { throw "Could not read https://github.com/$script:GitHubRepository/actions/runs/$RunId 20 times in a row: $status" }
        } elseif ($status -eq 'completed') {
            return
        } else {
            $failedReadsInARow = 0
        }
        Start-Sleep -Seconds 15
    }
}
