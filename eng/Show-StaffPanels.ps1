param(
    [Parameter(Mandatory)]
    [ValidateSet('player', 'mod', 'admin')]
    [string] $Role
)

# Starts the installed game once with this branch's add-on and made-up staff answers, and puts everything back afterwards.
$ErrorActionPreference = 'Stop'
$game = Join-Path $env:LOCALAPPDATA 'LithiumRR\Game'
$plugins = Join-Path $game 'BepInEx\plugins'
$addOn = Join-Path $plugins 'lithium-gameplay.dll'
$preview = Join-Path $plugins 'lithium-staff-preview.dll'
$backup = Join-Path $env:TEMP 'lithium-gameplay.before-preview.dll'

if (Get-Process | Where-Object { $_.ProcessName -match '^Rec_?Room' }) {
    throw 'Close Rec Room first.'
}

if (Test-Path $backup) {
    throw "An earlier preview did not finish. Copy $backup back to $addOn, then delete it."
}

foreach ($project in 'src/LithiumGameplay', 'eng/StaffPreview') {
    dotnet build (Join-Path $PSScriptRoot "../$project") -c Release -v quiet -nologo
    if ($LASTEXITCODE -ne 0) {
        throw "$project could not be built."
    }
}

Copy-Item $addOn $backup
try {
    Copy-Item (Join-Path $PSScriptRoot '../src/LithiumGameplay/bin/Release/net6.0/LithiumGameplay.dll') $addOn -Force
    Copy-Item (Join-Path $PSScriptRoot 'StaffPreview/bin/Release/net6.0/LithiumStaffPreview.dll') $preview -Force
    $env:SteamAppId = $env:SteamGameId = '471710'
    $env:LITHIUM_PREVIEW_ROLE = $Role
    Write-Output "Opening the game as $Role. Look at Settings > Misc in the watch. Close the game when you are done."
    $program = Get-ChildItem $game -Filter 'Rec*oom*.exe' | Select-Object -First 1
    Start-Process $program.FullName -ArgumentList '+mode:screen' -WorkingDirectory $game -Wait
}
finally {
    Remove-Item $preview -ErrorAction SilentlyContinue
    Copy-Item $backup $addOn -Force
    Remove-Item $backup
    Remove-Item Env:LITHIUM_PREVIEW_ROLE, Env:SteamAppId, Env:SteamGameId -ErrorAction SilentlyContinue
    Write-Output 'The add-on from before is back.'
}
