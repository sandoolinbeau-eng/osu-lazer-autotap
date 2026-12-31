# Shared helpers for the osu! AutoTap Windows installer / launcher / uninstaller.
# Compatible with Windows PowerShell 5.1 (built into Windows 10/11).

$script:TargetOsuVersion = '2026.1223.1'
$script:HookVersion = '1.0.0'
$script:HookFileName = 'OsuAutoTap.dll'

function Get-OsuAutoTapInstallDir {
    return (Join-Path $env:LOCALAPPDATA 'OsuAutoTap')
}

function Test-OsuDirectory {
    param([string]$Dir)

    if ([string]::IsNullOrWhiteSpace($Dir)) { return $false }
    if (-not (Test-Path -LiteralPath $Dir -PathType Container)) { return $false }

    foreach ($file in @('osu!.exe', 'osu!.dll', 'osu!.runtimeconfig.json', 'osu.Game.dll', 'osu.Game.Rulesets.Osu.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $Dir $file) -PathType Leaf)) { return $false }
    }

    return $true
}

function Find-OsuDirectory {
    $local = $env:LOCALAPPDATA
    $candidates = New-Object System.Collections.Generic.List[string]

    $candidates.Add((Join-Path $local 'osulazer\current'))
    $candidates.Add((Join-Path $local 'osulazer'))
    $candidates.Add((Join-Path $local 'Programs\osulazer\current'))
    $candidates.Add((Join-Path $local 'Programs\osulazer'))
    $candidates.Add((Join-Path $local 'osu!\current'))
    $candidates.Add((Join-Path $local 'osu!'))
    $candidates.Add((Join-Path $local 'Programs\osu!\current'))
    $candidates.Add((Join-Path $local 'Programs\osu!'))

    # Velopack keeps versioned app-* folders next to "current"; check newest first as a fallback.
    foreach ($root in @((Join-Path $local 'osulazer'), (Join-Path $local 'Programs\osulazer'))) {
        if (Test-Path -LiteralPath $root -PathType Container) {
            $versionDirs = Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -like 'app-*' } |
                Sort-Object Name -Descending
            foreach ($d in $versionDirs) {
                $candidates.Add($d.FullName)
            }
        }
    }

    foreach ($candidate in $candidates) {
        if (Test-OsuDirectory $candidate) { return $candidate }
    }

    # Velopack / Squirrel uninstall registry entries record the install folder.
    try {
        $uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
        if (Test-Path -LiteralPath $uninstallKey) {
            $entries = Get-ChildItem -LiteralPath $uninstallKey -ErrorAction SilentlyContinue
            foreach ($entry in $entries) {
                $props = Get-ItemProperty -LiteralPath $entry.PSPath -ErrorAction SilentlyContinue
                if ($null -eq $props) { continue }
                $name = [string]$props.DisplayName
                if ($name -notmatch '^osu!') { continue }
                $location = [string]$props.InstallLocation
                if (-not [string]::IsNullOrWhiteSpace($location)) {
                    if (Test-OsuDirectory $location) { return $location }
                    $current = Join-Path $location 'current'
                    if (Test-OsuDirectory $current) { return $current }
                }
            }
        }
    }
    catch {
        # registry lookup is best-effort
    }

    return $null
}

function Get-OsuVersion {
    param([string]$OsuDir)

    $rulesetDll = Join-Path $OsuDir 'osu.Game.Rulesets.Osu.dll'
    try {
        return [System.Reflection.AssemblyName]::GetAssemblyName($rulesetDll).Version.ToString()
    }
    catch {
        return 'unknown'
    }
}

function Test-TargetOsuVersion {
    param([string]$Version)

    if ([string]::IsNullOrWhiteSpace($Version)) { return $false }
    return $Version.StartsWith($script:TargetOsuVersion, [System.StringComparison]::Ordinal)
}

function Write-Utf8NoBom {
    param([string]$Path, [string]$Text)

    $encoding = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $Text, $encoding)
}

function Set-StartupHookSupported {
    <#
      Makes sure osu!.runtimeconfig.json allows .NET startup hooks by setting
      runtimeOptions.configProperties."System.StartupHookProvider.IsSupported" to true.
      The unmodified file is backed up to osu!.runtimeconfig.json.osuautotap.bak the first time.
      Returns $true when the file was changed, $false when it was already enabled.
    #>
    param([Parameter(Mandatory = $true)][string]$OsuDir)

    $path = Join-Path $OsuDir 'osu!.runtimeconfig.json'
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "osu!.runtimeconfig.json was not found in $OsuDir"
    }

    $text = [System.IO.File]::ReadAllText($path)
    $json = $text | ConvertFrom-Json

    if ($null -eq $json.runtimeOptions) {
        throw "Unexpected osu!.runtimeconfig.json format: missing runtimeOptions."
    }

    $current = $null
    if ($null -ne $json.runtimeOptions.configProperties) {
        $prop = $json.runtimeOptions.configProperties.PSObject.Properties['System.StartupHookProvider.IsSupported']
        if ($null -ne $prop) { $current = $prop.Value }
    }

    if ($current -eq $true) { return $false }

    $backup = $path + '.osuautotap.bak'
    if (-not (Test-Path -LiteralPath $backup -PathType Leaf)) {
        Copy-Item -LiteralPath $path -Destination $backup -Force
    }

    if ($null -ne $current) {
        $pattern = '("System\.StartupHookProvider\.IsSupported"\s*:\s*)false'
        $newText = [regex]::Replace($text, $pattern, '${1}true', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if ($newText -eq $text) {
            throw "Could not update System.StartupHookProvider.IsSupported in osu!.runtimeconfig.json (unexpected format)."
        }
    }
    else {
        if ($null -eq $json.runtimeOptions.configProperties) {
            $json.runtimeOptions | Add-Member -NotePropertyName 'configProperties' -NotePropertyValue (New-Object psobject) -Force
        }
        $json.runtimeOptions.configProperties | Add-Member -NotePropertyName 'System.StartupHookProvider.IsSupported' -NotePropertyValue $true -Force
        $newText = $json | ConvertTo-Json -Depth 20
    }

    $check = $newText | ConvertFrom-Json
    if ($check.runtimeOptions.configProperties.'System.StartupHookProvider.IsSupported' -ne $true) {
        throw "osu!.runtimeconfig.json validation failed after enabling startup hooks."
    }

    Write-Utf8NoBom -Path $path -Text $newText
    return $true
}

function Restore-StartupHookConfig {
    <#
      Reverts the runtimeconfig.json change. Restores the backup if present, otherwise flips the
      property back to false in place.
    #>
    param([Parameter(Mandatory = $true)][string]$OsuDir)

    $path = Join-Path $OsuDir 'osu!.runtimeconfig.json'
    $backup = $path + '.osuautotap.bak'

    if (Test-Path -LiteralPath $backup -PathType Leaf) {
        Copy-Item -LiteralPath $backup -Destination $path -Force
        Remove-Item -LiteralPath $backup -Force
        return 'restored original runtimeconfig.json from backup'
    }

    if (Test-Path -LiteralPath $path -PathType Leaf) {
        $text = [System.IO.File]::ReadAllText($path)
        $newText = [regex]::Replace($text, '("System\.StartupHookProvider\.IsSupported"\s*:\s*)true', '${1}false', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if ($newText -ne $text) {
            Write-Utf8NoBom -Path $path -Text $newText
            return 'set System.StartupHookProvider.IsSupported back to false'
        }
    }

    return 'nothing to restore'
}

function Get-SavedOsuDirectory {
    param([string]$InstallDir)

    $infoPath = Join-Path $InstallDir 'install.json'
    if (-not (Test-Path -LiteralPath $infoPath -PathType Leaf)) { return $null }

    try {
        $info = [System.IO.File]::ReadAllText($infoPath) | ConvertFrom-Json
        if ($null -ne $info.OsuDir -and -not [string]::IsNullOrWhiteSpace([string]$info.OsuDir)) {
            return [string]$info.OsuDir
        }
    }
    catch {
        return $null
    }

    return $null
}

function Write-InstallInfo {
    param([string]$InstallDir, [string]$OsuDir)

    $info = [ordered]@{
        OsuDir = $OsuDir
        TargetOsuVersion = $script:TargetOsuVersion
        HookVersion = $script:HookVersion
        InstalledAt = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ssK')
    }
    $json = $info | ConvertTo-Json
    Write-Utf8NoBom -Path (Join-Path $InstallDir 'install.json') -Text $json
}

function Get-ShortcutPaths {
    $paths = New-Object System.Collections.Generic.List[string]
    $desktop = [Environment]::GetFolderPath('Desktop')
    if (-not [string]::IsNullOrWhiteSpace($desktop)) {
        $paths.Add((Join-Path $desktop 'osu! (AutoTap).lnk'))
    }
    $programs = [Environment]::GetFolderPath('Programs')
    if (-not [string]::IsNullOrWhiteSpace($programs)) {
        $paths.Add((Join-Path $programs 'osu! AutoTap.lnk'))
    }
    return $paths.ToArray()
}

function New-OsuAutoTapShortcut {
    param([string]$LnkPath, [string]$LaunchScript, [string]$OsuDir)

    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($LnkPath)
    $shortcut.TargetPath = $powershell
    $shortcut.Arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $LaunchScript + '"'
    $shortcut.WorkingDirectory = Split-Path -Parent $LaunchScript
    if ($OsuDir) {
        $icon = Join-Path $OsuDir 'osu!.exe'
        if (Test-Path -LiteralPath $icon -PathType Leaf) { $shortcut.IconLocation = $icon + ',0' }
    }
    $shortcut.Description = 'Launch osu!lazer with AutoTap enabled'
    $shortcut.Save()
}

function Remove-OsuAutoTapShortcuts {
    foreach ($lnk in (Get-ShortcutPaths)) {
        if (Test-Path -LiteralPath $lnk -PathType Leaf) {
            Remove-Item -LiteralPath $lnk -Force -ErrorAction SilentlyContinue
            Write-Host "Removed shortcut: $lnk"
        }
    }
}
