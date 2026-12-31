# Launches osu!lazer with the AutoTap startup hook enabled.
# Run through the desktop shortcut / "Launch osu! with AutoTap.bat", or:
#   powershell -NoProfile -ExecutionPolicy Bypass -File "%LOCALAPPDATA%\OsuAutoTap\launch.ps1"
[CmdletBinding()]
param(
    [string]$OsuDir,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$OsuArgs
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$installDir = Get-OsuAutoTapInstallDir
$hookDll = Join-Path $installDir "hook\$($script:HookFileName)"
if (-not (Test-Path -LiteralPath $hookDll -PathType Leaf)) {
    throw "AutoTap is not installed in $installDir. Run Install.bat from the extracted zip first."
}

$explicitDir = -not [string]::IsNullOrWhiteSpace($OsuDir)
if (-not $explicitDir) { $OsuDir = Get-SavedOsuDirectory $installDir }
if (-not $explicitDir -and ([string]::IsNullOrWhiteSpace($OsuDir) -or -not (Test-OsuDirectory $OsuDir))) {
    # Saved folder disappeared or moved (e.g. a game update changed the versioned folder); detect again.
    $OsuDir = Find-OsuDirectory
}
if ([string]::IsNullOrWhiteSpace($OsuDir) -or -not (Test-OsuDirectory $OsuDir)) {
    throw 'Could not find osu!lazer. Re-run Install.bat, or pass -OsuDir "C:\path\to\osu!" to launch.ps1.'
}
$OsuDir = (Resolve-Path -LiteralPath $OsuDir).Path

$version = Get-OsuVersion $OsuDir
if (-not (Test-TargetOsuVersion $version)) {
    Write-Warning "AutoTap targets osu!lazer $script:TargetOsuVersion but found $version. The hook will log whether patching succeeded."
}

# Velopack updates replace osu!.runtimeconfig.json with a fresh copy in which startup hooks are
# disabled. Re-apply the switch on every launch so the game keeps working after updates.
$changed = Set-StartupHookSupported -OsuDir $OsuDir
if ($changed) {
    Write-Host 'osu!.runtimeconfig.json had been reset (likely by a game update); startup hooks re-enabled.'
}

$env:DOTNET_STARTUP_HOOKS = $hookDll
$env:OSU_AUTOTAP_OSU_DIR = $OsuDir

$exe = Join-Path $OsuDir 'osu!.exe'
$startParams = @{
    FilePath         = $exe
    WorkingDirectory = $OsuDir
    PassThru         = $true
}
if ($OsuArgs -and $OsuArgs.Count -gt 0) {
    $startParams.ArgumentList = $OsuArgs
}

Write-Host "Launching osu! with AutoTap: $exe"
$process = Start-Process @startParams
Write-Host "osu! started (PID $($process.Id)). AutoTap log: $(Join-Path $installDir 'hook\OsuAutoTap.log')"
