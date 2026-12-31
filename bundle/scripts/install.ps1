# Installs the osu! AutoTap startup hook for osu!lazer (PC / Windows).
# Run through Install.bat, or: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install.ps1
[CmdletBinding()]
param(
    [string]$OsuDir,
    [switch]$Force,
    [switch]$NoShortcuts
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$bundleDir = Split-Path -Parent $PSScriptRoot
$bundleHookDir = Join-Path $bundleDir 'hook'
$installDir = Get-OsuAutoTapInstallDir

Write-Host '=== osu! AutoTap installer ==='

foreach ($required in @((Join-Path $bundleHookDir $script:HookFileName), (Join-Path $bundleHookDir '0Harmony.dll'), (Join-Path $bundleHookDir 'config.ini'))) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
        throw "Bundle is incomplete: missing $required. Extract the whole zip before running Install.bat."
    }
}

if ([string]::IsNullOrWhiteSpace($OsuDir)) { $OsuDir = Find-OsuDirectory }
if ([string]::IsNullOrWhiteSpace($OsuDir) -or -not (Test-OsuDirectory $OsuDir)) {
    throw 'Could not find an osu!lazer installation. Pass -OsuDir "C:\path\to\osu!" (the folder containing osu!.exe).'
}
$OsuDir = (Resolve-Path -LiteralPath $OsuDir).Path

$version = Get-OsuVersion $OsuDir
Write-Host "osu! directory : $OsuDir"
Write-Host "osu! version   : $version"

if (-not (Test-TargetOsuVersion $version)) {
    $message = "This build of AutoTap targets osu!lazer $script:TargetOsuVersion, but found $version."
    if (-not $Force) {
        throw "$message Download the matching osu!lazer release, or re-run Install.bat -Force to try anyway (the hook logs whether patching succeeds)."
    }
    Write-Warning "$message Continuing because -Force was specified."
}

if (Get-Process -Name 'osu!' -ErrorAction SilentlyContinue) {
    Write-Warning 'osu! appears to be running. Close osu! before installing; the runtimeconfig.json change only takes effect on the next launch.'
}

# 1) Copy the payload to %LOCALAPPDATA%\OsuAutoTap (outside the osu! app folder so
#    Velopack updates do not delete the hook, config or log).
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $installDir 'hook') | Out-Null

foreach ($dll in @($script:HookFileName, '0Harmony.dll')) {
    Copy-Item -LiteralPath (Join-Path $bundleHookDir $dll) -Destination (Join-Path $installDir "hook\$dll") -Force
}

$configDst = Join-Path $installDir 'hook\config.ini'
if (-not (Test-Path -LiteralPath $configDst -PathType Leaf)) {
    Copy-Item -LiteralPath (Join-Path $bundleHookDir 'config.ini') -Destination $configDst -Force
}
else {
    Write-Host "Keeping existing config: $configDst"
}

foreach ($scriptFile in @('common.ps1', 'launch.ps1', 'uninstall.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $scriptFile) -Destination (Join-Path $installDir $scriptFile) -Force
}

# 2) Allow .NET startup hooks in osu!.runtimeconfig.json (backup kept for uninstall).
$changed = Set-StartupHookSupported -OsuDir $OsuDir
if ($changed) {
    Write-Host 'Enabled .NET startup hooks in osu!.runtimeconfig.json (original saved as osu!.runtimeconfig.json.osuautotap.bak).'
}
else {
    Write-Host 'osu!.runtimeconfig.json already allows startup hooks.'
}

Write-InstallInfo -InstallDir $installDir -OsuDir $OsuDir

# 3) Shortcuts.
if (-not $NoShortcuts) {
    $launchScript = Join-Path $installDir 'launch.ps1'
    foreach ($lnk in (Get-ShortcutPaths)) {
        try {
            New-OsuAutoTapShortcut -LnkPath $lnk -LaunchScript $launchScript -OsuDir $OsuDir
            Write-Host "Created shortcut: $lnk"
        }
        catch {
            Write-Warning "Could not create shortcut $lnk : $($_.Exception.Message)"
        }
    }
}

Write-Host ''
Write-Host 'Installed successfully.'
Write-Host 'Start osu! with the "osu! (AutoTap)" shortcut (or "Launch osu! with AutoTap.bat").'
Write-Host "Config : $configDst"
Write-Host "Log    : $(Join-Path $installDir 'hook\OsuAutoTap.log')"
Write-Host 'Note: Auto-tap only clicks for you. You still have to aim at circles and follow sliders.'
