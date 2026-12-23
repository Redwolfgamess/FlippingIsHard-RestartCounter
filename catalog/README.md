# FIH Mod Catalog submission

1. Publish the source repository and create a GitHub Release tagged `v1.6.7`. Attach `RestartCounter-1.6.7-release.zip` as a release asset.
2. Copy `entry.example.json` into the `mods` array in your fork of [FIH Mod Catalog](https://github.com/PgoTracker/FIH-ModCatalog). Replace `OWNER/REPOSITORY` with the public repository's owner and name, and `PUBLIC_AUTHOR_NAME` with the name to display.
3. Run `python3 scripts/validate.py` from the catalog checkout. The validator checks that the public repository has an installable release asset.
4. Open a pull request against the catalog's `main` branch. Leave speedrun approval fields out of the entry.

The release ZIP installs into `BepInEx/plugins/RestartCounter/` and supports normal BepInEx startup. Runtime toggling requires a compatible manager and has not been verified in-game with FIH Mod Manager's ScriptEngine. Keep the DLL in one location to avoid duplicate loading.
