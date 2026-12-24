function Show-TestRunSummary {
    <#
    .SYNOPSIS
    Shows the counts of one test run: failed, passed, skipped and in all, and how long it took

    .PARAMETER Run
    A result of Invoke-TestRun.

    .PARAMETER RunNumber
    Which of the runs this is.

    .PARAMETER Runs
    How many runs there are: with more than one, the line says which this is.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Run,
        [Parameter(Mandatory)][int]$RunNumber,
        [Parameter(Mandatory)][int]$Runs
    )

    $color = if ($Run.ExitCode -ne 0) { 'Yellow' } else { 'Green' }
    $which = if ($Runs -gt 1) { "Run $RunNumber of $Runs - " } else { '' }
    Write-Host "$($which)Failed: $($Run.Failed), Passed: $($Run.Succeeded), Skipped: $($Run.Skipped), Total: $($Run.Executed), Elapsed: $($Run.ElapsedSeconds) seconds" -ForegroundColor $color
}
