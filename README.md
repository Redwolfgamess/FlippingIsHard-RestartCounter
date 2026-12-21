# Restart Counter

A BepInEx 6 IL2CPP plugin for **Flipping is Hard**. It tracks restarts since the start of the local calendar day or the last manual reset, and exposes the count to an OBS Browser Source. An optional in-game counter uses the timer's TextMeshPro styling.

The display reads `Restarts Today - {today}/{total}` and appears while a game is loaded. The total comes from the game's restart statistic.

## Installation

1. Install BepInEx 6 for the game's IL2CPP version and launch the game once to generate its interop assemblies.
2. Close the game. Copy `RestartCounter.dll` into `BepInEx/plugins/RestartCounter/` inside the game directory.
3. Start the game. The plugin logs its startup and overlay server address in the BepInEx log.

## Controls

| Shortcut | Action |
| --- | --- |
| `Ctrl+K` | Reset the today count and use the current total as the new baseline. |
| `Ctrl+Shift+K` | Toggle the in-game counter. The preference is saved. |

Shortcuts are detected globally while the plugin is running. The in-game counter is off by default. The today count resets at local midnight. On first use, the first available total becomes the baseline.

## OBS setup

1. Add a **Browser Source** in OBS.
2. Set its URL to `http://127.0.0.1:17864/`.
3. Set its width and height to your canvas resolution, for example 1920X1080 or 2560x1440.
4. Launch the game and enter a run. 

The server listens only on the local PC. If nothing appears, check the BepInEx log for a server startup error, verify that only one copy of the plugin is installed, and refresh the Browser Source. The game must finish loading before the overlay becomes visible.

To customize the browser overlay, place `overlay.html` next to the plugin DLL. An optional `overlay-font.woff2`, `overlay-font.ttf`, or `overlay-font.otf` in the same directory can provide a browser font. Only use fonts you have permission to use. The default overlay is embedded in the DLL.

## Build from source

Requirements are the .NET 8 or newer SDK, a .NET 6 targeting pack (the SDK can restore it), and a local BepInEx 6 IL2CPP installation with generated `interop` assemblies. Game and BepInEx assemblies are referenced from your installation and are not included in this repository.

In PowerShell, set the game directory and build from the repository root.

```powershell
$env:FIH_GAME_DIR = 'C:\Games\Flipping is Hard'
dotnet build src/RestartCounter/RestartCounter.csproj -c Release
```

The DLL is written to `src/RestartCounter/bin/Release/net6.0/RestartCounter.dll`. You can also pass `-p:GameDir="C:\Games\Flipping is Hard"` to the build command. If BepInEx is elsewhere, pass `-p:BepInExDir="C:\path\to\BepInEx"` as well.

Run the game-independent tests with the .NET 8 SDK or newer.

```powershell
dotnet run --project tests/RestartCounter.Tests -c Release
```

The tests cover counter behavior, hotkey detection, and the local HTTP overlay. Building the plugin requires the game assemblies. Testing its Unity integration requires launching the game.

## Project layout

| Path | Purpose |
| --- | --- |
| `src/RestartCounter/RestartCounterPlugin.cs` | BepInEx entry point and service lifecycle |
| `src/RestartCounter/RestartCounterBehaviour.cs` | Unity updates, game statistics, and visibility |
| `src/RestartCounter/CounterSettings.cs` | Configuration persistence and migration |
| `src/RestartCounter/TodayCounter.cs` | Daily counter logic |
| `src/RestartCounter/HotkeyMonitor.cs` | Windows keyboard shortcuts |
| `src/RestartCounter/GameOverlay.cs` | Optional Unity UI |
| `src/RestartCounter/OverlayServer.cs` | Local HTTP server for OBS |
| `assets/overlay.html` | Embedded browser overlay |
| `tests/RestartCounter.Tests/` | Game-independent automated checks |

## License

The plugin source is available under the [MIT License](LICENSE). Flipping is Hard, BepInEx, Unity, and their respective components remain the property of their owners.
