function Invoke-GitHubRead {
    <#
    .SYNOPSIS
    What gh writes to standard output for a read from GitHub, the read tried again when GitHub's API answers with a server error

    .DESCRIPTION
    GitHub's API at times answers a read with an HTTP 502, and the same read succeeds when repeated: on 2026-12-07 one ended
    Compze's waits for a CI run while the run went on. So a server error is tried again, up to five times in all. Any other
    failure throws at once. As DbPool's GitHubReads.ps1.

    .PARAMETER GhArguments
    The arguments to gh, such as 'run', 'view', 123, '--json', 'status'.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string[]]$GhArguments)

    $PSNativeCommandUseErrorActionPreference = $false
    for ($attempt = 1; ; $attempt++) {
        $output = @(gh @GhArguments 2>&1)
        if ($LASTEXITCODE -eq 0) { return $output | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] } }
        if ($attempt -ge 5 -or "$output" -notmatch '\bHTTP 5\d\d\b') { throw "gh $GhArguments failed: $output" }
        Start-Sleep -Seconds (5 * $attempt)
    }
}
