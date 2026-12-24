function Show-FailedTests {
    <#
    .SYNOPSIS
    Lists the tests that failed, grouped by their class, under a heading; shows nothing when none failed

    .PARAMETER FailedTests
    The name of each failed test, as Invoke-TestRun gives them: the class's full name, a dot, and the method's, with its
    arguments, such as a matrix's combination, after it in parentheses.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyCollection()][string[]]$FailedTests)

    if ($FailedTests.Count -eq 0) { return }

    Write-Host "`n=== Failed tests ===" -ForegroundColor Red
    $uniqueFailedTests = @($FailedTests | Sort-Object -Unique)
    # The class is all before the last dot outside the parentheses of the arguments.
    $uniqueFailedTests |
        ForEach-Object { if ($_ -match '^(?<class>[^(]+)\.(?<test>[^.(]+(\(.*\))?)$') { [pscustomobject]@{ Class = $Matches.class; Test = $Matches.test } } else { [pscustomobject]@{ Class = $_; Test = $null } } } |
        Group-Object Class |
        Sort-Object Name |
        ForEach-Object {
            Write-Host $_.Name -ForegroundColor Red
            $_.Group | Where-Object Test | Sort-Object Test | ForEach-Object { Write-Host "   $($_.Test)" -ForegroundColor Red }
        }
    Write-Host "`nFailed tests: $($uniqueFailedTests.Count)" -ForegroundColor Red
}
