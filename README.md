# deSwitcher

A C# mod loader for People Playground by [Switch Studio](https://deswitchstudio.com).

People Playground's safe mode disables C# mods. deSwitcher loads them again and adds a protection layer: every mod is compiled and its IL is scanned for malicious code before it runs. Dangerous mods are held back behind an in-game warning, and known-bad mods are blocked from a signed list. The game's files are never changed, so Steam updates don't turn it off.

It works on People Playground 1.28 and on the old 1.27 branch, and loads mods from the `Mods` folder and from the Steam Workshop.

On 1.28 new and updated mods load right in the main menu, without a game restart. It also adds a new mods menu (the standard one stays available in the settings) and an item catalog you can move.

## Download

- [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3860961146)
- [deswitchstudio.com](https://deswitchstudio.com/mod/restore-mods)
- [GitHub releases](https://github.com/V01daZ/deSwitcher/releases)

## Install

Pick one of two ways. Both give you the same deSwitcher.

### 1. Installer (easiest)

1. Close People Playground.
2. Download [deSwitcher-Setup.exe](https://github.com/V01daZ/deSwitcher/releases/latest/download/deSwitcher-Setup.exe), open it and press **Install**. It finds the game, updates an older deSwitcher and keeps your mods and settings. If Windows says the publisher is unknown, press **More info** - **Run anyway**.
3. Start the game.

### 2. Just the files (no installer)

1. Close People Playground.
2. Open the [latest release](https://github.com/V01daZ/deSwitcher/releases/latest) and download the archive named `deSwitcher-<version>.zip`.
3. In Steam, right-click the game - **Manage** - **Browse local files**.
4. Unpack the whole archive into that folder, next to `People Playground.exe`, and replace the files if Windows asks. Do not put it in the `Mods` folder.
5. Start the game.

### Linux and Steam Deck

It works through Proton. In Steam, open the game's **Properties** - **Compatibility** and force Proton. Unpack the files (way 2) and set the launch options to:

```
WINEDLLOVERRIDES="version=n,b" %command%
```

The deSwitcher badge in the bottom-left corner of the main menu means it worked.

To remove it, open `deSwitcher\deSwitcher.exe` - **Settings** - **Remove deSwitcher from the game**.

## How it works

[Unity Doorstop](https://github.com/NeighTools/UnityDoorstop) (`version.dll`) starts `deSwitcher.Boot.dll` before the game. Boot hooks the game assembly in memory and hands over to the runtime, which compiles, scans and loads the mods in the main menu. Compiled mods are cached, so only new and changed ones are compiled again.

If the Workshop item is installed, Boot checks its signed file list on start and applies a newer version.

## Build

Requirements: Windows 10/11 with .NET Framework 4.8 and .NET SDK 8 or newer.

The runtime compiles against the game's own assemblies, which are not in this repo. Copy the DLLs from `People Playground_Data\Managed\` into the `third_party\refs` folders named by the `HintPath` references in `src\*\*.csproj`. Then run:

```powershell
powershell -ExecutionPolicy Bypass -File build\pack.ps1
```

The result is in `out\`. Unpack its contents into the game folder.

## Layout

- `src\Boot` - Doorstop entry point, startup hook, updates from the Workshop.
- `src\Runtime`, `src\Modes`, `src\Legacy` - mod loading, checks and in-game windows. `Modes` is for 1.28, `Legacy` for 1.27.
- `src\Core` - scanner, guard lists and signatures.
- `src\Compiler`, `src\Shim` - Roslyn mod compiler and compatibility shim.
- `src\Patcher`, `src\Patcher.Logic` - the launcher and its logic.
- `build` - packing script, Doorstop, sounds and install guides.
