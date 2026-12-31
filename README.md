# osu! AutoTap — auto-tapper for osu!lazer (Windows, PC)

An external .NET startup hook for **osu!lazer** that automatically taps for you in **osu!standard**: it presses and releases the Left/Right gameplay buttons at the right time while you aim. It works **without** selecting the built-in Relax mod, so it can be used with any mod combination and does not add the Relax "unranked" flag itself.

* Target: **osu!lazer 2026.1223.1** (win-x64 release, default Velopack install)
* Game mode: osu!standard only (not taiko / catch / mania)
* Platform: Windows 10/11 x64

> **Fair-play warning:** this is a cheat. Using it for online, ranked or submitted scores can get your osu! account restricted or banned, and osu!lazer stores replays and score data server-side. Nothing here is designed or claimed to be undetectable. Use it offline or on unsubmitted scores if you care about your account.

---

## What it does — and what it does not do

| Situation | AutoTap behaviour |
| --- | --- |
| Hit circle | Clicks automatically when **your cursor is hovering the circle** and it is inside the hit window. The game judges it as a normal hit (usually a Perfect). |
| Slider | Clicks the slider head automatically when hovered; holds the button while **your cursor is in the slider follow area**, then releases safely after the hold ends. You still have to follow the slider ball. |
| Spinner | Holds the button for the whole spinner. With `auto_spin=true` (default) it also supplies the rotation so the spinner is completed for you. |
| Your own mouse/keyboard clicks | Ignored while AutoTap is active (`OsuInputManager.AllowGameplayInputs=false`), so you do not double-tap or break slider holds. |
| Aim / cursor movement | **Not automated.** If the cursor is not on the circle or not following the slider, you miss exactly like normal play. |

"Auto-tap with no mistakes" therefore means **no clicking mistakes**: timing of every press is handled for you and hit windows are respected by the game's own judgement code. Misses caused by aim, slider tracking, or the optional `perfect_timing` mode still happen.

Other built-in behaviour:

* Only runs inside a live osu!standard `Player` session. It is never attached for the editor, replay playback, spectator play, or other rulesets.
* Pauses itself while the game is paused, and stands down if a replay is loaded.
* Does **not** attach when the built-in **Relax**, **Autoplay** or **Autopilot** mod is selected, to avoid double clicking / fighting the built-in automation.
* Press **F8** (configurable) during play to toggle AutoTap ON/OFF. The choice is saved to `config.ini`.
* Optional `perfect_timing=true` clicks only at the exact object start time like Relax's "Perfect timing" setting (harder, needs accurate aim; keeps the button held for the full slider duration).

## Requirements

* Windows 10 or 11, x64.
* osu!lazer **2026.1223.1** installed normally (Velopack layout, e.g. `%LOCALAPPDATA%\osulazer\current\osu!.exe`). Other versions: see [Game updates](#game-updates).
* Built-in Windows PowerShell 5.1 (no extra runtime needed).

## Install

1. Extract the **whole** zip to a folder (keep `Install.bat`, `scripts\` and `hook\` together).
   * If Windows marked the downloaded zip as blocked and PowerShell refuses to run the scripts, right-click the zip → Properties → check **Unblock** → extract again (the `.bat` files also pass `-ExecutionPolicy Bypass` themselves).
2. Close osu! if it is running.
3. Double-click **`Install.bat`**.
   * It auto-detects the usual osu!lazer locations (and the uninstall registry entry).
   * Not found or installed elsewhere? Run from a command prompt:
     ```bat
     Install.bat -OsuDir "D:\Games\osu!"
     ```
   * Different osu! version? `Install.bat -Force` installs anyway (the hook will log a warning and try its best).
   * No desktop/Start-menu shortcuts? Add `-NoShortcuts`.

What the installer changes:

* Copies the hook to `%LOCALAPPDATA%\OsuAutoTap\` (`hook\OsuAutoTap.dll`, `hook\0Harmony.dll`, `hook\config.ini`, scripts, `install.json`).
* Edits `<osu!>\osu!.runtimeconfig.json`: sets `runtimeOptions.configProperties."System.StartupHookProvider.IsSupported"` from `false` to `true` so the .NET runtime honours `DOTNET_STARTUP_HOOKS`. The untouched original is saved as `osu!.runtimeconfig.json.osuautotap.bak` (created once, restored on uninstall).
* Creates shortcuts **osu! (AutoTap)** on the Desktop and **osu! AutoTap** in the Start Menu.

No game DLLs are patched or replaced on disk. The DLL hook is only loaded when osu! is started through the AutoTap launcher, which sets the `DOTNET_STARTUP_HOOKS` environment variable for that process only.

## Play

1. Start osu! with the **osu! (AutoTap)** shortcut, `Launch osu! with AutoTap.bat`, or:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File "%LOCALAPPDATA%\OsuAutoTap\launch.ps1"
   ```
   Starting osu! from its own shortcut loads the game **without** AutoTap (safe default).
2. The launcher re-checks `osu!.runtimeconfig.json` on every start and re-enables startup hooks if a game update reset it.
3. Pick any osu!standard beatmap. When the gameplay session loads you should get an osu! notification: *"AutoTap active (F8 to toggle). Aim as usual; clicks are automatic."* (disable with `show_notifications=false`).
4. Aim at circles and follow sliders — clicks are automatic.
5. Press **F8** (or your configured key) during play to toggle AutoTap OFF / ON. The state is written back to `config.ini` and announced with a notification.

## Configuration

`%LOCALAPPDATA%\OsuAutoTap\hook\config.ini`:

| Key | Default | Meaning |
| --- | --- | --- |
| `enabled` | `true` | Master switch. Can also be toggled in-game with `toggle_key`; the toggle rewrites this file. |
| `toggle_key` | `F8` | Any osuTK `Key` name, e.g. `F8`, `F9`, `Insert`, `F12`. Invalid names fall back to `F8` (logged). |
| `perfect_timing` | `false` | `true` = press only at the object's exact start time (Relax "Perfect timing"). Sliders stay held for their full duration regardless of follow area, but still only track while your cursor is on them. |
| `auto_spin` | `true` | `true` = automatically complete spinners (rotation mirrored from the built-in Spun Out mod) while the button is held. |
| `show_notifications` | `true` | Show osu! notifications when AutoTap activates or is toggled. |

The config is read each time a gameplay ruleset loads, so after editing the file restart the map (or the game). Editing is not required for normal use. Lines starting with `#` or `;` are comments; unknown keys are ignored.

## Files and system changes

| Path | Purpose |
| --- | --- |
| `%LOCALAPPDATA%\OsuAutoTap\hook\OsuAutoTap.dll` | The startup hook (targets osu!lazer 2026.1223.1). |
| `%LOCALAPPDATA%\OsuAutoTap\hook\0Harmony.dll` | Harmony 2.4.3 (MIT) used to patch `OsuRuleset.CreateDrawableRulesetWith`. |
| `%LOCALAPPDATA%\OsuAutoTap\hook\config.ini` | Your configuration. |
| `%LOCALAPPDATA%\OsuAutoTap\hook\OsuAutoTap.log` | Diagnostic log (rotates to `OsuAutoTap.log.old` past 512 KB). |
| `%LOCALAPPDATA%\OsuAutoTap\*.ps1`, `install.json` | Installed launcher/uninstaller scripts and saved install info. |
| `<osu!>\osu!.runtimeconfig.json` (+ `.osuautotap.bak`) | Startup hook switch enabled; original kept as backup. |
| Desktop / Start Menu shortcuts | Launch osu! through `launch.ps1` with the hook enabled. |

## Uninstall

Run **`Uninstall.bat`** from the extracted zip (or `powershell -NoProfile -ExecutionPolicy Bypass -File "%LOCALAPPDATA%\OsuAutoTap\uninstall.ps1"`).

It restores `osu!.runtimeconfig.json` from the backup (or flips the switch back to `false`), removes both shortcuts and deletes `%LOCALAPPDATA%\OsuAutoTap\`. Useful switches: `-KeepConfig` (keep `hook\config.ini`) and `-OsuDir "<path>"` (if osu! was moved).

## Game updates

osu!lazer updates through Velopack and replaces its application folder, which resets `osu!.runtimeconfig.json` to `IsSupported: false`. The AutoTap launcher detects this automatically and re-enables the switch before starting the game, so no reinstall is needed for that part.

This hook build specifically targets **osu!lazer 2026.1223.1**. On a newer version it logs a warning and still attempts to patch `OsuRuleset.CreateDrawableRulesetWith`. If that method changed, the hook logs an `[ERROR]` and osu! starts normally, unmodified. Re-run `Install.bat -Force` (or wait for a matching build) after a game update.

## Troubleshooting

Check **`%LOCALAPPDATA%\OsuAutoTap\hook\OsuAutoTap.log`** first.

| Log / symptom | Meaning / fix |
| --- | --- |
| No `OsuAutoTap.log` at all | osu! was not started through the AutoTap shortcut/launcher, or `osu!.runtimeconfig.json` was not updated (read-only file, antivirus, or osu! installed in a protected folder). Re-run `Install.bat` as your user and launch via the shortcut. |
| `AutoTap not attached: built-in automation mod 'RX'/'AT'/'AP' ...` | Relax, Autoplay or Autopilot is selected. Turn it off to let AutoTap handle clicks. |
| `Failed to install AutoTap patch; osu! will keep running unmodified.` | Version mismatch or an unexpected runtime problem; see the exception below that line. Reinstall with the build matching your osu! version. |
| `AutoTap update failed; disabling AutoTap for this play.` | An exception occurred during gameplay; AutoTap released its buttons and disabled itself for that play. The game keeps running. Report the log if it persists. |
| `AutoTap active.` appears in log but circles are not clicked | AutoTap only clicks while the cursor hovers the circle inside the hit window; check that AutoTap is toggled ON (F8) and the notification appeared. |
| `Invalid toggle_key ...` | The key name in `config.ini` is not an osuTK `Key`; F8 is used instead. |

## Verification status (be honest)

Built and tested on an Android/ARM64 device (no Windows PC available):

* **Compiles** against the official osu!lazer 2026.1223.1 win-x64 assemblies (`refs/`) with .NET SDK 10.0.116 — 0 warnings, 0 errors.
* **27 unit tests pass** for the pure auto-tap engine and config parser (`src/run-unit-tests.sh`): leniency, hover requirement, hit window, 50 ms hold/release, Left/Right alternation, sliders, spinners, `perfect_timing`, config handling.
* **Startup-hook integration test passes** (`src/run-integration-test.sh`, run inside glibc Ubuntu with .NET 10 linux-arm64 because Harmony 2.4.x detours are unsupported on Android/bionic): the real runtime loads `OsuAutoTap.dll` through `DOTNET_STARTUP_HOOKS`, Harmony patches `OsuRuleset.CreateDrawableRulesetWith`, the postfix attaches `AutoTapComponent` for standard play and stands down for `OsuModRelax`, `OsuModAutoplay` and `OsuModAutopilot` — using the **real** `osu.Game.dll` / `osu.Game.Rulesets.Osu.dll` / `osu.Framework.dll` from the official package.
* **Installer/launcher/uninstaller logic tested** under PowerShell 7.5 on Linux with a mock osu! folder (auto-detect, version check, `-Force`, runtimeconfig backup/flip/restore, update re-apply on launch, env vars passed to the game process, config preservation, `-KeepConfig`, full uninstall).

**Not verified:** the hook has **not** been run inside the actual osu!lazer game client on Windows (clicking circles/sliders in live gameplay, cursor-hover detection, notification display, desktop-shortcut COM code). Those paths rely on the official API behaviour and the integration checks above; try it offline first and inspect the log if anything misbehaves.

## Building from source

Requires the .NET 10 SDK. `refs/` holds the reference assemblies extracted from the official 2026.1223.1 win-x64 package.

```bash
dotnet build src/OsuAutoTap/OsuAutoTap.csproj -c Release        # hook -> OsuAutoTap.dll + 0Harmony.dll
bash src/run-unit-tests.sh                                      # engine + config unit tests
bash src/run-integration-test.sh /path/to/osu-app-dir          # real startup-hook integration test
bash src/package-release.sh                                     # stage bundle/ and build dist/*.zip
```

Layout:

```
bundle/                  Windows end-user package (what goes into the zip)
  Install.bat, Uninstall.bat, Launch osu! with AutoTap.bat
  scripts/common.ps1, install.ps1, launch.ps1, uninstall.ps1
  hook/OsuAutoTap.dll, 0Harmony.dll, config.ini
src/OsuAutoTap/          startup hook + Harmony patch + engine + config
src/OsuAutoTap.Tests/    pure unit tests
src/OsuAutoTap.IntegrationHost/  host program for the startup-hook integration test
src/run-*.sh             test / packaging scripts
refs/                    osu!lazer 2026.1223.1 reference assemblies (build-time only)
dist/                    release zip + SHA-256
```

## License

Project code: MIT (see `LICENSE`). Bundled Harmony 2.4.3 (which embeds MonoMod): MIT, see `THIRD_PARTY_NOTICES.md`. Not affiliated with or endorsed by ppy Pty Ltd; osu! is a trademark of ppy Pty Ltd.
