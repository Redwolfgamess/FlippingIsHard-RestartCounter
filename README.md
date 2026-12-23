# Restart Counter

A BepInEx 6 IL2CPP plugin for **Flipping is Hard**. It tracks restarts since the start of the local calendar day or the last manual reset, and exposes the count to an OBS Browser Source. An optional in-game counter uses the timer's TextMeshPro styling. The default browser overlay attempts to draw the timer's glyphs from its TextMeshPro atlas.

The display reads `Restarts | Today: {today} | Total: {total}` and appears while a game is loaded. The total comes from the game's restart statistic.

## Customize the text

After launching the plugin once, close the game and edit `BepInEx/config/com.flippingishard.restartcounter.cfg`. Set the `TextTemplate` value in the `[Display]` section.

```ini
[Display]
Header = Restart Counter
TextTemplate = Restarts | Today: {today} | Total: {total}
```

`{today}` is the current daily count and `{total}` is the lifetime count. You can reorder or omit either placeholder and add your own text. The default is `Restarts | Today: {today} | Total: {total}`. Existing config files retain their saved template. Restart the game to apply changes to both displays.

`Header` is optional and defaults to blank. When set, it appears above the counter at 125% of the counter's font size. It also supports `{today}` and `{total}`. Leave it blank to hide the header.

The automatic game-font renderer needs glyphs for your chosen text. If the timer font lacks a character, OBS falls back to browser text. Use an `overlay-font` file to choose a specific browser font.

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

## Runtime unload and reload

The plugin implements BepInEx's `Unload()` lifecycle. A mod manager that supports invoking `Load()` and `Unload()` on Unity's main thread can disable and re-enable it during a run. Unload hides and destroys the plugin's UI, stops keyboard polling and the HTTP listener, and cancels pending font encoding. Re-enabling recreates the services.

Standard BepInEx startup still loads the DLL from `BepInEx/plugins`. Runtime toggling requires a compatible manager. IL2CPP keeps injected types registered for the lifetime of the game process, so use a manager that reuses the loaded assembly when toggling this plugin. Replacing the DLL with a different build may require a game restart.

To verify a compatible manager, enable the plugin during a run and toggle the in-game UI. Disable the plugin and confirm the UI disappears, shortcuts stop responding, and the local OBS endpoint stops responding. Re-enable it and confirm the counter and endpoint return once. Repeat in the lobby and check `BepInEx/LogOutput.log` for errors.

### Customize shortcuts

Close the game and edit `BepInEx/config/com.flippingishard.restartcounter.cfg`.

```ini
[Keybinds]
ResetToday = Ctrl+K
ToggleGameUI = Ctrl+Shift+K
```

Use `Ctrl`, `Shift`, `Alt`, or `Win` with one key. Examples include `Alt+F8`, `Ctrl+Home`, `Insert`, and `Ctrl+NumPad1`. Set either value to `None` to disable that shortcut. Restart the game to apply changes. Keybinds require the exact modifier combination, and Windows may reserve some shortcuts.

Letters, digits, F1–F24, NumPad0–NumPad9, arrow keys, and common navigation keys are supported. Named punctuation keys include `Minus`, `Equals`, `Comma`, `Period`, `Slash`, `Backslash`, `Semicolon`, `Quote`, `Backtick`, `LeftBracket`, and `RightBracket`. Invalid bindings use their defaults. If both actions share the same shortcut, the UI toggle is disabled and a warning is logged.

## OBS setup

1. Add a **Browser Source** in OBS.
2. Set its URL to `http://127.0.0.1:17864/`.
3. Set its width and height to your canvas resolution, for example 1920X1080 or 2560x1440.
4. Launch the game and enter a run. 

The server listens only on the local PC. If nothing appears, check the BepInEx log for a server startup error, verify that only one copy of the plugin is installed, and refresh the Browser Source. The game must finish loading before the overlay becomes visible.

### Automatic browser refresh

The overlay checks its content revision every two seconds. It reloads itself when the plugin version, embedded overlay files, custom `overlay.html`, or `overlay-font` changes. Custom files are monitored while the game runs. The reload adds a revision query parameter to bypass cached pages and scripts.

After upgrading from a version without automatic refresh, refresh the OBS Browser Source once so it loads the new refresh script. The Browser Source should use the URL above. Custom pages served by the plugin also receive the refresh script. Pages loaded directly from disk do not.

To customize the browser overlay, place `overlay.html` next to the plugin DLL. An optional `overlay-font.woff2`, `overlay-font.ttf`, or `overlay-font.otf` in the same directory can provide a browser font. Only use fonts you have permission to use. The default overlay is embedded in the DLL.

### Automatic game font

The default overlay captures the timer's TextMeshPro atlas in memory when a run is visible. It draws the required glyphs on a browser canvas and approximates the font's weight and shadow. No standalone font file is extracted or saved. An explicitly supplied `overlay-font` takes priority. PNG encoding runs on a background thread using managed code for IL2CPP compatibility.

If the atlas is unavailable, exceeds 2048 pixels in either dimension, uses multiple atlas pages for the required glyphs, or lacks the required characters, the overlay falls back to browser text. Check `http://127.0.0.1:17864/state` during a run for `fontCaptureStatus` and `fontAtlasVersion`. The BepInEx log reports capture errors. Custom HTML overlays can use the versioned `/font-atlas/{version}.png` and `.json` endpoints when the state includes `fontAtlasVersion`.

## Build from source

Requirements are the .NET 8 or newer SDK, a .NET 6 targeting pack (the SDK can restore it), and a local BepInEx 6 IL2CPP installation with generated `interop` assemblies. Game and BepInEx assemblies are referenced from your installation and are not included in this repository.

In PowerShell, set the game directory and build from the repository root.

```powershell
$env:FIH_GAME_DIR = 'C:\Games\Flipping is Hard'
dotnet build src/RestartCounter/RestartCounter.csproj -c Release
```

The DLL is written to `src/RestartCounter/bin/Release/net6.0/RestartCounter.dll`. You can also pass `-p:GameDir="C:\Games\Flipping is Hard"` to the build command. If BepInEx is elsewhere, pass `-p:BepInExDir="C:\path\to\BepInEx"` as well.

Run the game-independent tests with the .NET 8 SDK or newer and Node.js 18 or newer.

```powershell
dotnet run --project tests/RestartCounter.Tests -c Release
node --test tests/overlay.test.cjs
```

The tests cover counter behavior, hotkey detection, the local HTTP overlay, server restart, and PNG cancellation. Building the plugin requires the game assemblies. Testing its Unity integration requires launching the game.

## Project layout

The Unity component samples game state on the main thread. It updates the daily counter and publishes a JSON snapshot for the local HTTP server. The browser renders that state using either the captured timer glyphs or a browser font. Keyboard polling and PNG compression run outside the Unity update loop.

| Path | Purpose |
| --- | --- |
| `src/RestartCounter/RestartCounterPlugin.cs` | BepInEx entry point and service lifecycle |
| `src/RestartCounter/RestartCounterBehaviour.cs` | Unity updates, game statistics, and visibility |
| `src/RestartCounter/CounterSettings.cs` | Configuration persistence and migration |
| `src/RestartCounter/TodayCounter.cs` | Daily counter logic |
| `src/RestartCounter/HotkeyMonitor.cs` | Windows keyboard shortcuts |
| `src/RestartCounter/GameOverlay.cs` | Optional Unity UI |
| `src/RestartCounter/GameFontAtlas.cs` | Captures the timer's TextMeshPro atlas on the Unity thread |
| `src/RestartCounter/FontAtlasSnapshot.cs` | Managed atlas snapshot served to OBS |
| `src/RestartCounter/OverlayServer.cs` | Local HTTP server for OBS |
| `src/RestartCounter/OverlayAssets.cs` | Asset revisions and custom-file monitoring |
| `assets/overlay.html` | Embedded browser overlay |
| `assets/overlay.js` | Browser glyph rendering and fallback |
| `assets/overlay-refresh.js` | Automatic browser refresh |
| `tests/RestartCounter.Tests/` | Game-independent automated checks |

## License

The plugin source is available under the [MIT License](LICENSE). Flipping is Hard, BepInEx, Unity, and their respective components remain the property of their owners.

## Publishing

See [catalog submission instructions](catalog/README.md) for the FIH Mod Catalog entry and release steps. Release details are in [RELEASE_NOTES.md](RELEASE_NOTES.md).
