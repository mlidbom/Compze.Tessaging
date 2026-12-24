# Compze.Tessaging's development commands, the C-* commands: building, testing and releasing this repository.
# load-development-commands.ps1, at the repository's root, imports this checkout's copy. C-Get-Commands lists them.
# Cut down from Compze's DevScripts/Compze.psm1, whose structure it keeps.

$script:RepositoryRoot = Split-Path -Parent $PSScriptRoot
$script:SolutionPath = Join-Path $script:RepositoryRoot 'Compze.Tessaging.slnx'
$script:GitHubRepository = 'mlidbom/Compze.Tessaging'

# How many MSBuild nodes the commands' builds and cleans use unless given -MaxCpuCount: 8, or one for each logical processor
# on a machine with fewer. dotnet's own default, one for each logical processor, builds no faster on a machine with more,
# and takes more of its processor time (Compze's dev_docs/msbuild-node-counts-of-builds-and-test-runs.md).
$script:DefaultMaxCpuCount = [Math]::Min(8, [Environment]::ProcessorCount)
# How many test assemblies C-Test runs at once, and how many test collections xUnit runs at once within each, unless told
# otherwise: 8 each, or one for each logical processor on a machine with fewer, as Compze measured in the same document.
$script:DefaultMaxParallelTestAssemblies = [Math]::Min(8, [Environment]::ProcessorCount)
$script:DefaultMaxParallelTestThreads = [Math]::Min(8, [Environment]::ProcessorCount)

# Each file in Functions holds the command its name names, each in Functions/Internals a function the commands use.
$commandFiles = @(Get-ChildItem -Path (Join-Path $PSScriptRoot 'Functions') -Filter '*.ps1' -File)
$internalFiles = @(Get-ChildItem -Path (Join-Path (Join-Path $PSScriptRoot 'Functions') 'Internals') -Filter '*.ps1' -File)
foreach ($file in $commandFiles + $internalFiles) {
    . $file.FullName
}

# Only the C-* commands: the internal functions stay out of the session, and out of C-Get-Commands.
Export-ModuleMember -Function $commandFiles.BaseName
