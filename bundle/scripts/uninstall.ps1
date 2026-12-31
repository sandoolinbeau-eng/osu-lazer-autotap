# Removes osu! AutoTap: restores osu!.runtimeconfig.json, removes shortcuts and
# %LOCALAPPDATA%\OsuAutoTap.
[CmdletBinding()]
param(
    [string]$OsuDir,
    [switch]$KeepConfig
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$installDir = Get-OsuAutoTapInstallDir

Write-Host '=== osu! AutoTap uninstaller ==='

if ([string]::IsNullOrWhiteSpace($OsuDir)) { $OsuDir = Get-SavedOsuDirectory $installDir }
if ([string]::IsNullOrWhiteSpace($OsuDir)) { $OsuDir = Find-OsuDirectory }

if (-not [string]::IsNullOrWhiteSpace($OsuDir) -and (Test-Path -LiteralPath (Join-Path $OsuDir 'osu!.runtimeconfig.json') -PathType Leaf)) {
    $result = Restore-StartupHookConfig -OsuDir $OsuDir
    Write-Host "osu!.runtimeconfig.json: $result ($OsuDir)"
}
else {
    Write-Warning 'osu! directory not found; skipping runtimeconfig.json restore. If you moved osu!, restore osu!.runtimeconfig.json from osu!.runtimeconfig.json.osuautotap.bak manually.'
}

Remove-OsuAutoTapShortcuts

if (Test-Path -LiteralPath $installDir -PathType Container) {
    if ($KeepConfig) {
        Get-ChildItem -LiteralPath $installDir -Force | Where-Object { $_.Name -ne 'hook' } | Remove-Item -Recurse -Force
        $hookDir = Join-Path $installDir 'hook'
        if (Test-Path -LiteralPath $hookDir -PathType Container) {
            Get-ChildItem -LiteralPath $hookDir -Force | Where-Object { $_.Name -ne 'config.ini' } | Remove-Item -Recurse -Force
        }
        Write-Host "Removed program files; kept config in $(Join-Path $hookDir 'config.ini')."
    }
    else {
        try {
            Remove-Item -LiteralPath $installDir -Recurse -Force
            Write-Host "Removed $installDir"
        }
        catch {
            # Can happen if uninstall.ps1 was started from inside $installDir and Windows still
            # holds the file open. Everything else is already removed by then.
            Write-Warning "Could not fully remove $installDir : $($_.Exception.Message)"
        }
    }
}
else {
    Write-Host 'Install directory already absent.'
}

Write-Host 'Uninstalled. osu! will start normally without AutoTap.'
