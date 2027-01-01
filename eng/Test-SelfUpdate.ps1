param(
    [switch] $Automatic,
    [ValidateSet('None', 'Checksum', 'Start')]
    [string] $Problem = 'None'
)

$ErrorActionPreference = 'Stop'
$oldVersion = '1.0.0'
$newVersion = '9.9.9'
$repository = Split-Path $PSScriptRoot
$root = Join-Path ([IO.Path]::GetTempPath()) 'LithiumRR-update-preview'
$old = Join-Path $root 'build\old\LithiumRR-UpdatePreview.exe'
$new = Join-Path $root 'build\new\LithiumRR-UpdatePreview.exe'
$program = Join-Path $root 'program\LithiumRR-Launcher.exe'
$release = Join-Path $root "release\v$newVersion"
$updates = Join-Path $root 'data\Updates'

function Publish-Preview([string] $version, [string] $output) {
    dotnet publish (Join-Path $repository 'tests/UpdatePreview') -c Release -r win-x64 --self-contained true -v quiet `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded -p:Version=$version -o $output
    if ($LASTEXITCODE -ne 0) { throw "The preview of version $version could not be built." }
}

function Get-Sha256([string] $path) { (Get-FileHash -Algorithm SHA256 $path).Hash.ToLowerInvariant() }

function Reset-Preview([string] $problem) {
    foreach ($folder in 'program', 'release', 'data') {
        $path = Join-Path $root $folder
        if (Test-Path $path) { Remove-Item $path -Recurse -Force }
    }

    New-Item -ItemType Directory -Force (Split-Path $program), $release | Out-Null
    Copy-Item $old $program
    $asset = Join-Path $release 'LithiumRR-Launcher-win-x64.exe'
    Copy-Item $new $asset
    [IO.File]::WriteAllText((Join-Path $release 'SHA256SUMS.txt'), "$(Get-Sha256 $asset)  LithiumRR-Launcher-win-x64.exe`n")
    if ($problem -eq 'Checksum') {
        $stream = [IO.File]::Open($asset, 'Open', 'ReadWrite')
        try {
            $stream.Position = [long]($stream.Length / 2)
            $byte = $stream.ReadByte()
            $stream.Position--
            $stream.WriteByte($byte -bxor 1)
        }
        finally { $stream.Dispose() }
    }

    $env:LITHIUM_UPDATE_PREVIEW = $root
    $env:LITHIUM_UPDATE_PREVIEW_BREAK_START = if ($problem -eq 'Start') { '1' } else { '0' }
}

function Get-Preview { @(Get-Process -Name 'LithiumRR-Launcher*' -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$root\*" }) }

function Wait-For([string] $what, [scriptblock] $condition, [int] $seconds = 60) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt $seconds) {
        $result = & $condition
        if ($result) { return $result }
        Start-Sleep -Milliseconds 100
    }

    throw "This did not happen within $seconds seconds: $what"
}

function Find-Element([string] $name) {
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    foreach ($process in Get-Preview) {
        if ($process.MainWindowHandle -ne 0) {
            $window = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
            $found = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
            if ($found) { return $found }
        }
    }
}

function Invoke-Button([string] $name) {
    $button = Wait-For "the button '$name'" { Find-Element $name }
    $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Assert-True([bool] $condition, [string] $what) {
    if (-not $condition) { throw "Failed: $what" }
    Write-Output "  ok: $what"
}

function Assert-Clean {
    Wait-For 'no leftover files' { -not (Get-ChildItem (Split-Path $program) | Where-Object Name -ne 'LithiumRR-Launcher.exe') -and -not (Get-ChildItem $updates -ErrorAction SilentlyContinue) } | Out-Null
    Write-Output '  ok: no leftover files'
}

function Stop-Preview {
    foreach ($process in Get-Preview) { Stop-Process -Id $process.Id -Force; $process.WaitForExit(10000) | Out-Null }
}

function Test-Update([string] $problem) {
    Write-Output "Problem: $problem"
    Reset-Preview $problem
    $before = Get-Sha256 $program
    $started = Start-Process $program -PassThru
    Invoke-Button 'Update Now'
    switch ($problem) {
        'None' {
            Wait-For 'the old launcher closes' { $started.HasExited } | Out-Null
            Wait-For "version $newVersion opens" { Find-Element "Version $newVersion" } | Out-Null
            Assert-True ((Get-Sha256 $program) -eq (Get-Sha256 $new)) "the launcher file is version $newVersion"
        }
        'Checksum' {
            Wait-For 'the checksum problem is shown' { Find-Element 'Try Again' } | Out-Null
            Assert-True (-not $started.HasExited) 'the launcher stays open'
            Assert-True ((Get-Sha256 $program) -eq $before) 'the launcher file did not change'
        }
        'Start' {
            Wait-For 'the old launcher closes' { $started.HasExited } | Out-Null
            Wait-For "version $oldVersion opens again with a notice" { (Find-Element "Version $oldVersion") -and (Find-Element 'Try Again') } | Out-Null
            Assert-True ((Get-Sha256 $program) -eq $before) "the launcher file is version $oldVersion again"
        }
    }

    Assert-Clean
    Stop-Preview
}

if (Get-Preview) { throw 'Close the update preview first.' }
Publish-Preview $oldVersion (Split-Path $old)
Publish-Preview $newVersion (Split-Path $new)

if (-not $Automatic) {
    Reset-Preview $Problem
    Start-Process $program
    Write-Output "Version $oldVersion is open. Click Update Now to update it to version $newVersion. Everything is in $root."
    return
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
try {
    Test-Update 'None'
    Test-Update 'Checksum'
    Test-Update 'Start'
    Write-Output 'The self-update works.'
}
finally {
    Stop-Preview
}
