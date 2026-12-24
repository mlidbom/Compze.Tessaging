function Get-LastCompileOfEachProject {
    <#
    .SYNOPSIS
    The last compile of each project of the solution in a configuration: when it wrote the project's assembly, and the
    warnings it reported

    .DESCRIPTION
    MSBuild reports a project's warnings only in a build that compiles it, so a build in which a project is up to date says
    nothing of the warnings its code holds. The compiler keeps them instead: each compile of a project writes the warnings
    it reported to an error log, X.sarif, beside the assembly it compiled, obj\Debug\net11.0\X.dll (ErrorLog in
    Directory.Build.targets). Every build writes it, Rider's too, so it tells of the last compile, whoever ran it.

    A project's last compile is the one that wrote its latest assembly of the configuration: one left behind by an earlier
    target framework is passed over.

    A project's warnings are unknown when the error log beside its assembly is missing, or older than the assembly: a build
    that writes none compiled it last. They are also unknown for a project with no compiled assembly to be found, so that
    no project counts as having no warnings unseen.

    .PARAMETER Configuration
    The configuration whose compiles to look at: Debug or Release.

    .OUTPUTS
    PSCustomObject for each project the solution builds, with properties:
    - Project: the project's name
    - CompiledAtUtc: when its last compile wrote its assembly, or $null when no compiled assembly was found
    - Warnings: the warnings its last compile reported, each a line as MSBuild writes a warning, or $null when unknown
    - WhyTheWarningsAreUnknown: when Warnings is $null, why
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Configuration)

    function Get-ProjectFilesTheSolutionBuilds {
        ([xml](Get-Content -Raw -LiteralPath $script:SolutionPath)).SelectNodes('//Project') |
            ForEach-Object { Join-Path $script:RepositoryRoot $_.GetAttribute('Path') }
    }

    function Get-LatestCompiledAssembly([string]$ProjectFile) {
        # obj\<configuration>\<target framework>\X.dll; never ...\ref\X.dll
        $configurationFolder = Join-Path (Join-Path (Split-Path -Parent $ProjectFile) 'obj') $Configuration
        if (-not (Test-Path -LiteralPath $configurationFolder)) { return $null }
        [System.IO.Directory]::EnumerateFiles($configurationFolder, "$([System.IO.Path]::GetFileNameWithoutExtension($ProjectFile)).dll", [System.IO.SearchOption]::AllDirectories) |
            ForEach-Object { [System.IO.FileInfo]::new($_) } |
            Where-Object { $_.Directory.Parent.Name -eq $Configuration } |
            Sort-Object LastWriteTimeUtc -Descending |
            Select-Object -First 1
    }

    function Read-WarningsFromErrorLog([string]$ErrorLog, [string]$ProjectFile) {
        # SARIF 1.0, as Directory.Build.targets asks of the compiler. It logs the warnings suppressed in the source too, with their suppressionStates.
        $results = (Get-Content -Raw -LiteralPath $ErrorLog | ConvertFrom-Json).runs[0].results
        $results |
            Where-Object { $_.level -eq 'warning' -and -not $_.suppressionStates } |
            ForEach-Object { Format-AsMSBuildWritesAWarning -Result $_ -ProjectFile $ProjectFile }
    }

    function Format-AsMSBuildWritesAWarning($Result, [string]$ProjectFile) {
        $where = 'CSC '
        if ($Result.locations) {
            $resultFile = $Result.locations[0].resultFile
            $where = "$(([System.Uri]$resultFile.uri).LocalPath)($($resultFile.region.startLine),$($resultFile.region.startColumn))"
        }
        "$where`: warning $($Result.ruleId): $($Result.message) [$ProjectFile]"
    }

    function New-LastCompile([string]$ProjectFile, $CompiledAtUtc, $Warnings, $WhyTheWarningsAreUnknown) {
        [pscustomobject]@{
            Project                  = [System.IO.Path]::GetFileNameWithoutExtension($ProjectFile)
            CompiledAtUtc            = $CompiledAtUtc
            Warnings                 = $Warnings
            WhyTheWarningsAreUnknown = $WhyTheWarningsAreUnknown
        }
    }

    foreach ($projectFile in (Get-ProjectFilesTheSolutionBuilds)) {
        $assembly = Get-LatestCompiledAssembly -ProjectFile $projectFile
        if ($null -eq $assembly) {
            New-LastCompile $projectFile -CompiledAtUtc $null -Warnings $null -WhyTheWarningsAreUnknown "no compiled assembly of it in a $Configuration folder under its obj folder"
            continue
        }

        $errorLog = Get-Item -LiteralPath ([System.IO.Path]::ChangeExtension($assembly.FullName, '.sarif')) -ErrorAction SilentlyContinue
        if ($null -eq $errorLog) {
            New-LastCompile $projectFile -CompiledAtUtc $assembly.LastWriteTimeUtc -Warnings $null -WhyTheWarningsAreUnknown 'no error log beside its assembly'
        } elseif ($errorLog.LastWriteTimeUtc -lt $assembly.LastWriteTimeUtc) {
            New-LastCompile $projectFile -CompiledAtUtc $assembly.LastWriteTimeUtc -Warnings $null -WhyTheWarningsAreUnknown 'its error log is older than its assembly'
        } else {
            $warnings = @(Read-WarningsFromErrorLog -ErrorLog $errorLog.FullName -ProjectFile $projectFile)
            New-LastCompile $projectFile -CompiledAtUtc $assembly.LastWriteTimeUtc -Warnings $warnings -WhyTheWarningsAreUnknown $null
        }
    }
}
