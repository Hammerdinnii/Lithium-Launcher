param(
    [Parameter(Mandatory)]
    [string] $Path
)

$ErrorActionPreference = 'Stop'
$process = Start-Process -FilePath (Resolve-Path $Path) -PassThru
$title = ''

try {
    for ($second = 0; $second -lt 60 -and $title -ne 'LithiumRR Launcher'; $second++) {
        Start-Sleep -Seconds 1
        $process.Refresh()
        if ($process.HasExited) {
            throw "The launcher closed by itself with exit code $($process.ExitCode)."
        }

        $title = $process.MainWindowTitle
    }

    if ($title -ne 'LithiumRR Launcher') {
        throw 'The launcher did not show its window within 60 seconds.'
    }

    Write-Output "The launcher opened its window: $title"
}
finally {
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id
    }
}
