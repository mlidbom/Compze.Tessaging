function C-Test {
    <#
    .SYNOPSIS
    Builds the solution, then runs its specifications, and says which failed and why

    .DESCRIPTION
    Builds as C-Build does, unless given -NoBuild, then runs every test assembly of Compze.Tessaging.slnx with dotnet test,
    or with -Filter only the tests that match, -Iterations times. After each run it counts the tests that passed, failed
    and were skipped, and names each that failed.

    The [PCT] tests run once for each combination of database, DI container and transport that
    src/TestUsingPluggableComponentCombinations lists, or that -Combinations gives. Their databases come from a DbPool
    service, on this machine unless the build sets CompzeDbPoolService. The performance specifications run without
    asserting their timings, as in CI, unless the environment variable COMPZE_PERFORMANCE_TESTS_STRESS_TEST_ONLY is false.

    When a test process crashes, such as by Environment.FailFast, the console shows only
    [FATAL ERROR] Xunit.Sdk.TestPipelineException. So after the failed tests, it shows what that test process wrote to
    standard error, which says why, with its middle cut when it is long. The run's results are then kept, and it says where.

    Sets $LASTEXITCODE to 0 on success and 1 on failure, and reports a failure as an error of its own, so that
    `pwsh -Command "...; C-Test"` exits 1 too. A test run fails when dotnet test does, which includes a test process that
    crashed without reporting a failed test, and when a filter matches no test.

    .PARAMETER NoBuild
    Runs the tests of the last build, without building.

    .PARAMETER Clean
    Runs C-Clean before the build.

    .PARAMETER Configuration
    The configuration to build and test: Debug, the default, or Release, as CI tests on Linux.

    .PARAMETER MaxCpuCount
    How many MSBuild nodes the build before the tests uses: C-Build's -MaxCpuCount. How many test assemblies run at once is
    -MaxParallelAssemblies.

    .PARAMETER Combinations
    Runs the [PCT] tests on these combinations instead of those in src/TestUsingPluggableComponentCombinations: one or more,
    each written as a line of that file, <database>:<container>:<transport>, such as 'PgSql:Microsoft:NamedPipes'. The
    databases are MsSql, MySql and PgSql, the containers Microsoft and Autofac, the transports NamedPipes and Tcp. A *
    stands for each of them: '*:Microsoft:Tcp'. The file stays as it is, and it works with -NoBuild too.

    .PARAMETER Filter
    Runs only the tests that match this filter, passed to dotnet test --filter, such as
    "FullyQualifiedName~ExactlyOnce". A filter that matches no test fails the run.

    .PARAMETER Iterations
    Runs the tests this many times, and sums up how each run went: for a specification suspected of failing now and then.

    .PARAMETER SingleThreadedTesting
    Runs one test at a time: the test assemblies one after another, and within each, no test collections in parallel.

    .PARAMETER MaxParallelAssemblies
    Runs at most this many test assemblies at once: by default 8, or one for each logical processor on a machine with fewer.
    0 leaves it to MSBuild, which runs one for each logical processor.

    .PARAMETER MaxParallelThreads
    Runs at most this many test collections at once within each test assembly (xUnit's MaxParallelThreads): by default 8, or
    one for each logical processor on a machine with fewer, which is xUnit's own default. 0 leaves it to xUnit.

    .PARAMETER DumpHungTestsAfterMinutes
    When above 0, a test host whose test runs this long is dumped, fully, and ended, so that a hang fails the run with a dump
    of where it hung, among the run's results. CI gives 10.

    .PARAMETER KeepResultsIn
    Keeps each test run's results, its TRX files with each failure's message and stack trace, and any dumps, in a folder of
    its own under this folder. By default they are deleted once counted, unless a test process crashed. A relative path is
    relative to the current folder.

    .PARAMETER ShowOutput
    Shows, after each test run, what each test that passed wrote to its test output, xUnit's ITestOutputHelper, such as a
    performance specification's measurements: dotnet test's console shows only a failed test's. Meant for a run with -Filter.

    .EXAMPLE
    C-Test

    .EXAMPLE
    C-Test -Combinations 'PgSql:Microsoft:NamedPipes', 'MsSql:Autofac:Tcp'

    .EXAMPLE
    C-Test -NoBuild -Filter "FullyQualifiedName~ExactlyOnce" -Iterations 20

    .EXAMPLE
    C-Test -Configuration Release -DumpHungTestsAfterMinutes 10 -KeepResultsIn TestResults
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidGlobalVars', '')]
    param(
        [switch]$NoBuild,
        [switch]$Clean,
        [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
        [ValidateRange(1, [int]::MaxValue)][int]$MaxCpuCount = $script:DefaultMaxCpuCount,
        [string[]]$Combinations,
        [string]$Filter,
        [ValidateRange(1, [int]::MaxValue)][int]$Iterations = 1,
        [switch]$SingleThreadedTesting,
        [ValidateRange(0, [int]::MaxValue)][int]$MaxParallelAssemblies = $script:DefaultMaxParallelTestAssemblies,
        [ValidateRange(0, [int]::MaxValue)][int]$MaxParallelThreads = $script:DefaultMaxParallelTestThreads,
        [ValidateRange(0, [int]::MaxValue)][int]$DumpHungTestsAfterMinutes = 0,
        [string]$KeepResultsIn,
        [switch]$ShowOutput
    )

    if (-not $NoBuild) {
        C-Build -Clean:$Clean -Configuration $Configuration -MaxCpuCount $MaxCpuCount
        if ($LASTEXITCODE -ne 0) {
            Write-CommandFailure -Command $PSCmdlet -Message 'The build failed, so no tests ran.'
            return
        }
    }

    Set-CombinationsTheBuiltTestsRead -Combinations $Combinations -Configuration $Configuration
    if (-not $env:COMPZE_PERFORMANCE_TESTS_STRESS_TEST_ONLY) {
        $env:COMPZE_PERFORMANCE_TESTS_STRESS_TEST_ONLY = 'true'
    }

    if ($KeepResultsIn) {
        $KeepResultsIn = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($KeepResultsIn)
    }
    $runs = @()
    for ($iteration = 1; $iteration -le $Iterations; $iteration++) {
        if ($Iterations -gt 1) {
            Write-Host "`n=== Test run $iteration of $Iterations ===" -ForegroundColor Cyan
        }
        $run = Invoke-TestRun -Configuration $Configuration -Filter $Filter -SingleThreaded:$SingleThreadedTesting -MaxParallelAssemblies $MaxParallelAssemblies -MaxParallelThreads $MaxParallelThreads -DumpHungTestsAfterMinutes $DumpHungTestsAfterMinutes -KeepResultsIn $KeepResultsIn
        $runs += $run

        if ($ShowOutput) {
            Show-OutputOfPassedTests -OutputOfPassedTests $run.OutputOfPassedTests
        }
        Show-TestRunSummary -Run $run -RunNumber $iteration -Runs $Iterations
        Show-FailedTests -FailedTests $run.FailedTests
        Show-OutputOfCrashedTestProcesses -TestAssemblyRuns $run.TestAssemblyRuns
    }

    if ($Iterations -gt 1) {
        Show-TestRunsSummary -Runs $runs
    }

    $failedRuns = @($runs | Where-Object ExitCode -ne 0)
    $failedTests = ($runs | Measure-Object -Property Failed -Sum).Sum
    # A test process that crashes, or is ended for a hang, in the first test it runs reports no test, though the filter matched it.
    $aTestProcessEndedEarly = [bool]($runs | Where-Object { $_.AbortedRuns -gt 0 -or ($_.TestAssemblyRuns | Where-Object TestProcessCrashed) })
    if ($Filter -and -not $aTestProcessEndedEarly -and ($runs | Measure-Object -Property Executed -Sum).Sum -eq 0) {
        Write-CommandFailure -Command $PSCmdlet -Message "The filter $Filter matched no test."
    } elseif ($failedRuns.Count -gt 0) {
        Write-CommandFailure -Command $PSCmdlet -Message "$($failedRuns.Count) of $Iterations test run(s) failed, with $failedTests failed test(s)$(Get-FailuresWithNoFailedTestDescription -Runs $runs)."
    } else {
        $global:LASTEXITCODE = 0
    }
}
