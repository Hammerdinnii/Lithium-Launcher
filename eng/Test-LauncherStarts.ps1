param(
    [Parameter(Mandatory)]
    [string] $Path,

    [switch] $AfterUpdate
)

$ErrorActionPreference = 'Stop'
$launcher = (Resolve-Path $Path).Path
$start = @{ FilePath = $launcher; PassThru = $true }
$leftovers = @()
if ($AfterUpdate) {
    $updates = Join-Path $env:LOCALAPPDATA 'LithiumRR\Updates'
    $staged = Join-Path $updates 'LithiumRR-Launcher-0.0.1.exe'
    $leftovers = "$launcher.old", $staged
    New-Item -ItemType Directory -Force $updates | Out-Null
    $leftovers | ForEach-Object { Set-Content $_ 'left by an update' }
    $start.ArgumentList = '--cleanup-update', "`"$staged`""
}

$process = Start-Process @start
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
    for ($second = 0; $second -lt 20 -and ($leftovers | Where-Object { Test-Path $_ }); $second++) {
        Start-Sleep -Seconds 1
    }

    if ($leftovers | Where-Object { Test-Path $_ }) {
        throw 'The launcher did not delete the files left by an update.'
    }

    if ($AfterUpdate) {
        Write-Output 'The launcher deleted the files left by an update.'
    }
}
finally {
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id
    }
}
