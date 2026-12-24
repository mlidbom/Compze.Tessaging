function Invoke-TestRun {
    <#
    .SYNOPSIS
    Runs the solution's tests once, with dotnet test, and returns what each test assembly's run came to

    .DESCRIPTION
    Shows dotnet test's output as it comes, less its noise (Select-TestOutputWorthShowing). The counts are read from the TRX
    file each test assembly writes, not from the console: test hosts running side by side can write their summaries onto one
    console line, which a count from the console misses.

    .PARAMETER Configuration
    The configuration whose build to test.

    .PARAMETER Filter
    Runs only the tests that match this filter, passed to dotnet test --filter.

    .PARAMETER SingleThreaded
    Runs one test at a time: the test assemblies one after another, and within each, no test collections in parallel.

    .PARAMETER MaxParallelAssemblies
    Runs at most this many test assemblies at once (MSBuild's -m). 0 leaves it to MSBuild. Ignored with SingleThreaded.

    .PARAMETER MaxParallelThreads
    Runs at most this many test collections at once within each test assembly (xUnit's MaxParallelThreads). 0 leaves it to
    xUnit. Ignored with SingleThreaded.

    .PARAMETER DumpHungTestsAfterMinutes
    When above 0, a test host whose test runs this long is dumped, fully, and ended (dotnet test's --blame-hang). The dump is
    among the run's results.

    .PARAMETER KeepResultsIn
    Moves the run's results, its TRX files and any dumps, into a folder of their own under this folder once counted. By
    default they are deleted, unless a test process crashed: then they are left where they were written, under the
    temporary folder.

    .OUTPUTS
    PSCustomObject with:
    - Failed, Succeeded, Skipped, Executed: the counts of tests; Skipped counts those not run
    - FailedTests: the name of each failed test, as the results give it
    - ExitCode: dotnet test's
    - ElapsedSeconds: how long the run took
    - AbortedRuns: how many test assembly runs aborted, which report no failed test
    - AssembliesWithNoTestHost: the test assemblies whose run aborted for want of a test host
    - AssembliesNotFound: the test assemblies dotnet test didn't find, as of a test project that isn't built
    - TestAssemblyRuns: for each test assembly that ran a test or whose test process crashed, its Path; whether it Passed:
      its run completed, with no test failing and its test process alive to the end; how many FailedTests it had; the Errors
      its run reported; whether its TestProcessCrashed; the Output its TRX file holds, which is what its test process wrote
      to standard error; and its ResultsFile, or nothing when it was deleted
    - OutputOfPassedTests: for each test that passed and wrote to its test output, its TestName and its Output, in lines
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Configuration,
        [string]$Filter,
        [switch]$SingleThreaded,
        [int]$MaxParallelAssemblies = $script:DefaultMaxParallelTestAssemblies,
        [int]$MaxParallelThreads = $script:DefaultMaxParallelTestThreads,
        [int]$DumpHungTestsAfterMinutes = 0,
        [string]$KeepResultsIn
    )

    $resultsDirectory = Join-Path ([IO.Path]::GetTempPath()) "compze-tessaging-test-results-$([guid]::NewGuid())"
    $testArguments = @('test', $script:SolutionPath, '--no-build', '--configuration', $Configuration, '--logger', 'trx', '--results-directory', $resultsDirectory)
    if ($Filter) {
        $testArguments += @('--filter', $Filter)
    }
    if ($DumpHungTestsAfterMinutes -gt 0) {
        $testArguments += @('--blame-hang', '--blame-hang-timeout', "$($DumpHungTestsAfterMinutes)min", '--blame-hang-dump-type', 'full')
    }
    $runSettings = @()
    if ($SingleThreaded) {
        $testArguments += '-m:1'
        $runSettings += 'xUnit.ParallelizeTestCollections=false'
    } else {
        if ($MaxParallelAssemblies -gt 0) { $testArguments += "-m:$MaxParallelAssemblies" }
        if ($MaxParallelThreads -gt 0) { $runSettings += "xUnit.MaxParallelThreads=$MaxParallelThreads" }
    }
    # RunSettings arguments go last, after --.
    if ($runSettings) {
        $testArguments += @('--') + $runSettings
    }

    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    # Each line shows as dotnet test writes it, so that a run shows its progress and a stall as they happen; $testOutput keeps
    # every line for what is counted from it below.
    dotnet @testArguments 2>&1 | Tee-Object -Variable testOutput | Select-TestOutputWorthShowing | ForEach-Object { Write-Host $_ }
    $exitCode = $LASTEXITCODE
    $stopwatch.Stop()

    $failed = 0
    $succeeded = 0
    $skipped = 0
    $executed = 0
    $failedTests = @()
    $testAssemblyRuns = @()
    $outputOfPassedTests = @()

    # The DLLs of the test assemblies dotnet test ran, as it says when it starts each.
    $testAssemblyFiles = @($testOutput | ForEach-Object { if ("$_" -match '^Test run for (.+\.dll) \(\.NETCoreApp,Version=') { $Matches[1] } })

    if (Test-Path -LiteralPath $resultsDirectory) {
        # A TRX file's path is read literally: VSTest names a file whose name is taken with a suffix such as "[1]", which a
        # wildcard path would read as a character class.
        foreach ($resultsFile in Get-ChildItem -LiteralPath $resultsDirectory -Filter *.trx) {
            [xml]$results = Get-Content -LiteralPath $resultsFile.FullName -Raw
            foreach ($result in $results.TestRun.Results.UnitTestResult) {
                $executed++
                switch ($result.outcome) {
                    'Passed' { $succeeded++ }
                    'NotExecuted' { $skipped++ }
                    default { $failed++; $failedTests += $result.testName }
                }
                $outputOfTheTest = "$($result.Output.StdOut)".TrimEnd()
                if ($result.outcome -eq 'Passed' -and $outputOfTheTest) {
                    $outputOfPassedTests += [pscustomobject]@{ TestName = $result.testName; Output = @($outputOfTheTest -split '\r?\n') }
                }
            }
            # Each TRX file holds one test assembly's run. Its outcome is Completed only when no test failed and the test
            # process lived to the end: a test process that crashes makes it Failed, though the console's summary for it may
            # read Passed! A crashed test process shows in the console only as [FATAL ERROR] Xunit.Sdk.TestPipelineException;
            # what it wrote to standard error before it ended, such as Environment.FailFast's message and stack, xUnit's adapter
            # puts in the TRX file's standard output.
            $standardOutput = "$($results.TestRun.ResultSummary.Output.StdOut)".TrimEnd()
            $output = if ($standardOutput) { @($standardOutput -split '\r?\n') } else { @() }
            $testProcessCrashed = [bool]($output -match '^\[xUnit\.net [\d:.]+\]\s+Test process crashed with exit code ')
            # A test definition's storage is the DLL's path. A test process that crashes before its first test's result leaves
            # no test definition: then the path is that of the DLL dotnet test ran, of the assembly xUnit's adapter discovered
            # tests in.
            $testDefinition = @($results.TestRun.TestDefinitions.UnitTest)[0]
            $path = if ($testDefinition) {
                $testDefinition.storage
            } elseif ($testProcessCrashed) {
                $discoveredAssembly = @($output | ForEach-Object { if ($_ -match '^\[xUnit\.net [\d:.]+\]\s+Discovering:\s+(.+)$') { $Matches[1].Trim() } })[0]
                $testAssemblyFile = @($testAssemblyFiles | Where-Object { [System.IO.Path]::GetFileNameWithoutExtension($_) -eq $discoveredAssembly })[0]
                if (-not $testAssemblyFile) {
                    throw "A test process crashed, and its test assembly, '$discoveredAssembly', is not among those dotnet test said it ran. Its run's results are in $($resultsFile.FullName)"
                }
                $testAssemblyFile.ToLowerInvariant()
            }
            if ($path) {
                $testAssemblyRuns += [pscustomobject]@{
                    Path               = $path
                    Passed             = $results.TestRun.ResultSummary.outcome -eq 'Completed'
                    FailedTests        = @($results.TestRun.Results.UnitTestResult | Where-Object { $_.outcome -notin 'Passed', 'NotExecuted' }).Count
                    Errors             = @($results.TestRun.ResultSummary.RunInfos.RunInfo | Where-Object outcome -eq 'Error' | ForEach-Object Text)
                    TestProcessCrashed = $testProcessCrashed
                    Output             = $output
                    ResultsFile        = $resultsFile.FullName
                }
            }
        }

        # A crashed test process's output is shown only in part when it is long, so the results are then left where they
        # are, for the rest of it.
        if ($KeepResultsIn) {
            New-Item -ItemType Directory -Force -Path $KeepResultsIn | Out-Null
            Copy-Item -LiteralPath $resultsDirectory -Destination $KeepResultsIn -Recurse
            Remove-Item -LiteralPath $resultsDirectory -Recurse -Force
            $keptResultsDirectory = Join-Path $KeepResultsIn (Split-Path -Leaf $resultsDirectory)
            $testAssemblyRuns | ForEach-Object { $_.ResultsFile = Join-Path $keptResultsDirectory (Split-Path -Leaf $_.ResultsFile) }
        } elseif (-not ($testAssemblyRuns | Where-Object TestProcessCrashed)) {
            Remove-Item -LiteralPath $resultsDirectory -Recurse -Force
            $testAssemblyRuns | ForEach-Object { $_.ResultsFile = $null }
        }
    }

    [pscustomobject]@{
        Failed                   = $failed
        Succeeded                = $succeeded
        Skipped                  = $skipped
        Executed                 = $executed
        FailedTests              = $failedTests
        ExitCode                 = $exitCode
        ElapsedSeconds           = [math]::Round($stopwatch.Elapsed.TotalSeconds, 1)
        # An aborted test assembly run reports no failed test: its host couldn't start, or crashed.
        AbortedRuns              = @($testOutput | Where-Object { "$_" -match '^Test Run Aborted' }).Count
        AssembliesWithNoTestHost = @($testOutput | ForEach-Object { if ("$_" -match "^Could not find testhost for test source '(.+)'\.") { [System.IO.Path]::GetFileName($Matches[1]) } })
        AssembliesNotFound       = @($testOutput | ForEach-Object { if ("$_" -match '^The test source file "(.+)" provided was not found\.') { [System.IO.Path]::GetFileName($Matches[1]) } })
        TestAssemblyRuns         = $testAssemblyRuns
        OutputOfPassedTests      = $outputOfPassedTests
    }
}
