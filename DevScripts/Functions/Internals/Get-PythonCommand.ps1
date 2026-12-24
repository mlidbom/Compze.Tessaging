function Get-PythonCommand {
    <#
    .SYNOPSIS
    The command that runs Python 3 on this machine: python3, as on Linux, or python, as on Windows; throws when neither does
    #>
    [CmdletBinding()]
    param()

    foreach ($name in 'python3', 'python') {
        $command = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($command -and "$(& $command.Source --version 2>&1)" -match '^Python 3\.') { return $command.Source }
    }
    throw 'Neither python3 nor python runs Python 3 on this machine, and .github/scripts/check_the_release.py needs it.'
}
