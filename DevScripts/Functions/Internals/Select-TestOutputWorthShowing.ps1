function Select-TestOutputWorthShowing {
    <#
    .SYNOPSIS
    Passes on the lines of dotnet test's output worth showing: all but its noise

    .DESCRIPTION
    Leaves out VSTest's version and startup lines, the line naming each test assembly as its run starts and each TRX file
    as it is written, the lines for each skipped test, and, for a run with a filter, the line for each test assembly with
    no test that matches it.

    .PARAMETER InputObject
    A line of dotnet test's output.

    .EXAMPLE
    dotnet test | Select-TestOutputWorthShowing | ForEach-Object { Write-Host $_ }
    #>
    [CmdletBinding()]
    param([Parameter(ValueFromPipeline)]$InputObject)

    process {
        $line = "$InputObject"
        $isNoise = [string]::IsNullOrWhiteSpace($line) -or
            $line -match '^VSTest version' -or
            $line -match '^Starting test execution, please wait\.\.\.' -or
            $line -match '^A total of \d+ test files matched the specified pattern\.' -or
            $line -match '^Test run for .+\.dll \(\.NETCoreApp,Version=' -or
            $line -match '^Results File: .+\.trx$' -or
            $line -match '^\s+Skipped .+\[\d+\s+\w+\]' -or
            $line -match '^\[xUnit\.net \d+:\d+:\d+\.\d+\]\s+.+\[SKIP\]' -or
            $line -match '^No test matches the given testcase filter '
        if (-not $isNoise) {
            $InputObject
        }
    }
}
