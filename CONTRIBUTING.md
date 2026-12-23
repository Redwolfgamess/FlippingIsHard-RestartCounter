# Contributing

Build instructions and prerequisites are in the [README](README.md).

Before submitting a change, run the game-independent checks from the repository root.

```powershell
dotnet run --project tests/RestartCounter.Tests -c Release
node --test tests/overlay.test.cjs
```

If you have the game and BepInEx installed, also build the plugin and verify changes in a run and in the lobby. Include the relevant BepInEx log when reporting a problem. Remove personal paths or other private information from logs before sharing them.

Keep game assemblies and generated build outputs out of commits. Update the README when changing controls, installation, or build requirements.
