function Set-CombinationsTheBuiltTestsRead {
    <#
    .SYNOPSIS
    Writes the combinations of database, container and transport to test into the built test projects' copies of
    TestUsingPluggableComponentCombinations, which is where the [PCT] tests read them

    .DESCRIPTION
    A build copies src/TestUsingPluggableComponentCombinations into each test project's output folder. With -Combinations
    this overwrites the copies and leaves the file as it is. Without, it copies the file over them again.

    The copies it overwrites get a time stamp far in the past. A build copies the file over a copy that is older, so any
    build, Rider's too, puts the file's own combinations back.

    Throws when no test project has a copy: nothing is built in the configuration.

    .PARAMETER Combinations
    The combinations, each as a line of the file, such as 'PgSql:Microsoft:NamedPipes'. None: those in the file.

    .PARAMETER Configuration
    The configuration whose output folders to write to.
    #>
    [CmdletBinding()]
    param(
        [AllowNull()][AllowEmptyCollection()][string[]]$Combinations,
        [Parameter(Mandatory)][string]$Configuration
    )

    $fileName = 'TestUsingPluggableComponentCombinations'
    $copies = @(Get-ChildItem -Path (Join-Path $script:RepositoryRoot 'test' '*' 'bin' $Configuration '*' $fileName) -File)
    if (-not $copies) { throw "No test project's $Configuration output folder has a copy of ${fileName}: build first." }

    foreach ($copy in $copies) {
        if ($Combinations) {
            Set-Content -LiteralPath $copy.FullName -Value (@('# Written by C-Test -Combinations. The next build, or C-Test, puts back the combinations of src.') + $Combinations)
            (Get-Item -LiteralPath $copy.FullName).LastWriteTimeUtc = [datetime]::new(2000, 1, 1, 0, 0, 0, [DateTimeKind]::Utc)
        } else {
            Copy-Item -LiteralPath (Join-Path $script:RepositoryRoot 'src' $fileName) -Destination $copy.FullName
        }
    }
}
