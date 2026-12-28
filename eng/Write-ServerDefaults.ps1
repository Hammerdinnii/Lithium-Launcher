$ErrorActionPreference = 'Stop'
$folder = Join-Path $PSScriptRoot '../manifests'
$source = Join-Path $folder 'server-defaults.json'

if ($env:SERVER_URL -or $env:REALTIME -or $env:VOICE -or $env:CHAT) {
    $source = Join-Path $folder 'server-defaults.local.json'
    [ordered]@{
        serverUrl = $env:SERVER_URL
        photon = [ordered]@{
            realtimeAppId = $env:REALTIME
            voiceAppId = $env:VOICE
            chatAppId = $env:CHAT
        }
    } | ConvertTo-Json | Set-Content -Path $source -Encoding utf8
    Write-Output 'The server defaults come from the repository secrets.'
}

$defaults = Get-Content $source -Raw | ConvertFrom-Json
$values = $defaults.serverUrl, $defaults.photon.realtimeAppId, $defaults.photon.voiceAppId, $defaults.photon.chatAppId
if ($values | Where-Object { -not $_ }) {
    Write-Output '::warning title=Server defaults are not complete::Players will have to enter a missing server address in Settings. Missing Photon App IDs come from /launcher/config.json on the server.'
}
