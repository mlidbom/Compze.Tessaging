function C-Build {
    <#
    .SYNOPSIS
    Builds the whole solution, Compze.Tessaging.slnx, and counts the warnings in every project

    .DESCRIPTION
    Builds Compze.Tessaging.slnx, every project, in Debug unless given -Configuration. With -Clean, C-Clean runs first.

    After the build it says how many projects it compiled, and counts the warnings in every project, compiled or not, in its
    last line: "Warnings in all 11 projects: 0, of which this build reported 0." MSBuild reports a project's warnings only
    in a build that compiles it, so its own "0 Warning(s)" after an up-to-date build says nothing of the code. For each
    project it didn't compile, C-Build lists the warnings its last compile reported, which the compiler wrote to an error
    log beside the assembly it compiled (ErrorLog in Directory.Build.targets; any build writes it, Rider's too). A project
    whose last compile left no error log is named, and the count says it leaves that project out: C-Build -Clean compiles
    every project again.

    Builds with 8 MSBuild nodes, or one for each logical processor on a machine with fewer, unless given -MaxCpuCount.
    MSBuild and its nodes run below normal priority, so that the rest of the machine's work comes first.

    Sets $LASTEXITCODE to 0 on success and 1 on failure, and reports a failure as an error of its own, so that
    `pwsh -Command "...; C-Build"` exits 1 too. Warnings don't fail it: the code builds with none, and the count says so.

    .PARAMETER Clean
    Runs C-Clean before building, so that every project compiles.

    .PARAMETER Configuration
    The configuration to build: Debug, the default, or Release, as CI builds on Linux.

    .PARAMETER MaxCpuCount
    How many MSBuild nodes the build uses, and the clean before it: by default 8, or one for each logical processor on a
    machine with fewer. MSBuild keeps them after the build, for the next build to reuse, unless the environment variable
    MSBUILDDISABLENODEREUSE is 1.

    .EXAMPLE
    C-Build

    .EXAMPLE
    C-Build -Clean -Configuration Release
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidGlobalVars', '')]
    param(
        [switch]$Clean,
        [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
        [ValidateRange(1, [int]::MaxValue)][int]$MaxCpuCount = $script:DefaultMaxCpuCount
    )

    if ($Clean) {
        C-Clean -Configuration $Configuration -MaxCpuCount $MaxCpuCount
    }

    # The file logger writes each warning the build reports, for the report of every project's warnings. Quiet, or MSBuild
    # would pass it every detail from each node.
    $warningsTheBuildReportedLog = Join-Path (Join-Path $script:RepositoryRoot 'obj') "warnings-the-last-c-build-reported.$Configuration.log"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $warningsTheBuildReportedLog) | Out-Null
    $buildStartedAtUtc = [DateTime]::UtcNow
    dotnet build $script:SolutionPath --configuration $Configuration (Get-ArgumentsThatKeepABuildToItsShareOfTheMachine -MaxCpuCount $MaxCpuCount) -fileLogger "-fileLoggerParameters:LogFile=$warningsTheBuildReportedLog;WarningsOnly;Verbosity=quiet"
    if ($LASTEXITCODE -ne 0) {
        Write-CommandFailure -Command $PSCmdlet -Message 'The build failed.'
        return
    }

    Get-EveryProjectsWarningsReport -Configuration $Configuration -BuildStartedAtUtc $buildStartedAtUtc -WarningsTheBuildReportedLog $warningsTheBuildReportedLog
    $global:LASTEXITCODE = 0
}
