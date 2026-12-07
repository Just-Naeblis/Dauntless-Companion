# Dauntless Companion
Version 2.6.1

- Health bars: a bar for each behemoth you hit, drawn over the game.
- Hunt Stats: lifetime stats per weapon type.
- Build Search: finds armor sets for the perk combinations you want, marks owned gear, saves and pins builds.
- Tweaks: optional gameplay changes. Some only work in hunts you host.

The launcher or other mods may add their own health bars, tweaks or paks. If you see two of the same thing, such as two health bars or a tweak applied twice, turn one copy off. If a launcher pak does the same job as a Tweaks option here, turn that option off in the Tweaks menu.

## Install
1. Copy the mod folder to `<game folder>\Archon\Binaries\Win64\ue4ss\Mods`.
2. Enable modded mode and DauntlessCompanion in the launcher.
3. Start the game. The first start builds the overlay, which takes a second or two.

## Uninstall
Turn off all tweaks and restart the game. Or, with the game closed, delete the tweak `_P.pak` files you enabled from `Archon\Content\Paks`. Then disable the mod in the launcher, or delete the folder. Quit the overlay from its tray icon. Nothing is installed anywhere else.

## Health bars
- A behemoth gets a bar after you hit it. The bar shows its name, health and %.
- Number Format shortens big numbers (109.2K).
- Up to 2 bars by default (Max Health Bars, 1 to 4). Extra bars stack. Stack Horizontally puts them side by side.
- Part health bars are off by default.
- Bars hide 30 s after your last hit, when the behemoth dies, or when you return to Ramsgate or the menu.
- Profiles: the Health Bars footer has 5 profile slots. Each one saves the Health Bar, Part Health Bars, Enrage & Aethercharge and Layout & Motion settings plus bar position and size. Pick an empty slot to save your current bars into it, or a saved one to switch to it.

## Build Search
- Pick a weapon type and a weapon, or None for any weapon of that type.
- Armor: leave on Any, or lock any pieces.
- Perks: left-click adds (+6, then +3), right-click removes.
- Reads the launcher save (`state.json`) and never changes it.
- Owned Gear Only limits results to builds you can make now. Press Refresh after getting new gear.
- On a card: star saves, pin shows the build in game, share copies a link or screenshot.
- Import Build reads a build link from your clipboard. Build links from the Dauntless Forever launcher and from this mod work in both.

## settings.ini
Same sections as the window, in `data\settings.ini`. Most changes apply on save. A value that can't be read keeps its default and the reason is logged. Delete the file to get a fresh one.

## Hunt Stats
- Tracks stats on the hidden server copy on your PC. Hunts hosted by others are not counted, because the mod cannot reach the server copy.
- The Lifetime tab adds up every weapon. Each weapon type has its own tab.
- Saved to `data\hunt-stats.ini`. Reset Stats clears them and cannot be undone.
- Turn off with the Enabled button, or `hunt_stats = false`.
- Turning them on needs a restart for the hooks to fire.

## Tweaks
Off by default. Each takes effect at the next game start. Grouped by who needs it:
- **Host** (works for everyone in the hunt): Determined Spawn, More Behemoths, Instant Grip.
- **Host & Client**: Bounty Reroll.
- **Client** (your game only): Cutscene Skip, Menu Skip, No Vignette, No AFK Kick.

Most tweaks are `_P.pak` files. Turning one on copies it into `Archon\Content\Paks`, and turning it off deletes it. No Vignette and No AFK Kick have no pak, the mod handles them in game.

## Keys
| Key | Action |
|---|---|
| F1 | Settings window |
| F2 | Move mode on / off |
| F4 | Clear bars and pinned build |

In move mode, Ctrl+Alt+Arrows moves the bars, Ctrl+Shift+Arrows resizes them, and Ctrl+Alt+Home and Ctrl+Shift+Home reset position and size.

Change keys on Settings > Keybinds. If your graphics driver uses Ctrl+Alt+Arrows to rotate the screen, turn that off or change the keybind.

## How it works
- `Scripts\main.lua` (UE4SS mod): reads behemoth health and sends it to the overlay over a named pipe (`\\.\pipe\DauntlessCompanion`). With Transport set to File, it writes `data\healthbar.json` instead. With every tweak off, it only reads game values.
- `src\*.cs`: the overlay and settings window. No network.
- `healthbar-overlay.ps1`: builds the overlay on your PC with the C# compiler from .NET Framework 4 (part of Windows), then starts it. It rebuilds only when `src\` changes.

## Performance
- Pipe updates 30 times a second by default (Pipe Update Rate, 4 to 60). The overlay redraws only when something changes.
- The overlay is a separate program, so a crash in it does not crash the game. With the pipe, a hung overlay can freeze the game. If that happens often, set Transport to File (`data_transport = file`) and restart.
- With Transport set to File, the Lua mod rewrites `data\healthbar.json` during a fight, at most 4 times a second, and the overlay reads it.

## Auto-start
The mod starts `healthbar-overlay.ps1` with hidden PowerShell and `-ExecutionPolicy Bypass`, for that run only. If antivirus blocks it, allow the folder, or set `auto_start_overlay = false` and run:
```
powershell -ExecutionPolicy Bypass -File healthbar-overlay.ps1
```
Quit the overlay from its tray icon (right-click > Exit). Starting it replaces any older copy.

## Files
- `build\DauntlessCompanion.exe` and `.build`: the built overlay. Safe to delete; rebuilt at next start.
- `data\settings.ini`: all settings.
- `data\ui-state.json`: bar and window position and size, and bar profiles. Delete to reset. This also removes your profiles.
- `data\healthbar-overlay.log`: only when Overlay Log is on.
- `data\healthbar-build.log`: why the overlay failed to build.
- Mod log lines go to `UE4SS.log`, tagged `[DauntlessCompanion]`.

## Troubleshooting
- **No tray icon**: read `data\healthbar-build.log`. The game folder must not be read-only, and antivirus may block the exe.
- **Never shows**: turn on Overlay Log, hit a behemoth, and check `healthbar-overlay.log` for "Game isn't in front (<name> is)". Add `game_process = <name>` to `settings.ini`.
- **Bars missing**: use Borderless Windowed or Windowed mode. Exclusive Fullscreen will hide the overlay.
- **Owned gear wrong**: press Refresh on Find Builds.

## Legal
Dauntless Companion is free software under the GNU Affero General Public License, version 3 (AGPL-3.0-only). The full text is in LICENSE. You may use, change and share it, and anything you share that is based on it must stay under the same license with its source available. There is no warranty.

Not made, endorsed or supported by Forte Labs, Phoenix Labs or Epic Games. "Dauntless" and related names belong to their owners.

The pictures and icons in the assets folder, other than the UI icons, use art from Dauntless, which belongs to Phoenix Labs. They aren't covered by this license. The pak files in the paks folder are changed copies of Dauntless game files and aren't covered by it either.

This mod uses:
- Dauntless Forever (https://github.com/addison2k/DauntlessForever), AGPL-3.0.
- UE4SS (https://github.com/UE4SS-RE/RE-UE4SS), MIT license, the Lua mod loader this mod runs on.
- Tabler Icons (https://tabler.io/icons), MIT license, for the UI icons in the assets\ui folder.
- Dauntless Builder (https://github.com/atomicptr/dauntless-builder-reforged), public domain, the item data for Build Search (`data\build-data.txt`).
