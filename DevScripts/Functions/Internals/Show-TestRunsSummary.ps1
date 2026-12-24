function Show-TestRunsSummary {
    <#
    .SYNOPSIS
    Shows how each of several test runs went, how many failed, and each test that failed in any of them

    .PARAMETER Runs
    The results of Invoke-TestRun, in the order they ran.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][object[]]$Runs)

    Write-Host "`n=== The $($Runs.Count) test runs ===" -ForegroundColor Cyan
    for ($index = 0; $index -lt $Runs.Count; $index++) {
        $run = $Runs[$index]
        $outcome = if ($run.ExitCode -eq 0) { 'passed' } else { 'FAILED' }
        Write-Host "Run $(($index + 1).ToString().PadLeft(2, '0')): $outcome, with $($run.Failed) failed, $($run.Succeeded) passed and $($run.Skipped) skipped of $($run.Executed)" -ForegroundColor $(if ($run.ExitCode -eq 0) { 'Green' } else { 'Red' })
    }

    $failedRuns = @($Runs | Where-Object ExitCode -ne 0).Count
    Write-Host "`n$($Runs.Count - $failedRuns) of $($Runs.Count) runs passed." -ForegroundColor $(if ($failedRuns -gt 0) { 'Red' } else { 'Green' })

    $testsThatFailed = @($Runs | ForEach-Object { $_.FailedTests } | Sort-Object -Unique)
    if ($testsThatFailed.Count -gt 0) {
        Write-Host "`n=== The tests that failed in any run ===" -ForegroundColor Red
        $testsThatFailed | ForEach-Object { Write-Host $_ -ForegroundColor Red }
    }
}
