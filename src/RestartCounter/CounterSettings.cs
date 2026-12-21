using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace RestartCounter;

internal sealed class CounterSettings
{
    private const string LegacyGuid = "local.restartcounter.fih";
    private readonly ConfigFile config;
    private readonly ConfigEntry<string> date;
    private readonly ConfigEntry<int> lastTotal;
    private readonly ConfigEntry<int> count;
    private readonly ConfigEntry<bool> gameUi;

    public TodayCounter Today { get; }
    public bool GameUiEnabled => gameUi.Value;

    public CounterSettings(ConfigFile config, ManualLogSource logger)
    {
        this.config = config;
        config.SaveOnConfigSet = false;
        date = config.Bind("Today", "Date", "", "Local calendar date.");
        lastTotal = config.Bind("Today", "LastTotal", -1, "Last observed game restart total.");
        count = config.Bind("Today", "Count", 0, "Restarts observed today.");
        gameUi = config.Bind("Game UI", "Enabled", false,
            "Show the restart counter in game. Toggle with Ctrl+Shift+K.");

        // Import only while the new values are at their defaults to preserve newer settings.
        if (date.Value == "" && lastTotal.Value == -1 && count.Value == 0 && !gameUi.Value)
            ImportLegacyConfig(logger);

        Today = new TodayCounter(date.Value, lastTotal.Value, count.Value);
        config.Save();
    }

    private void ImportLegacyConfig(ManualLogSource logger)
    {
        string path = Path.Combine(Paths.ConfigPath, LegacyGuid + ".cfg");
        if (!File.Exists(path)) return;

        try
        {
            var legacy = new ConfigFile(path, false) { SaveOnConfigSet = false };
            date.Value = legacy.Bind("Today", "Date", "").Value;
            lastTotal.Value = legacy.Bind("Today", "LastTotal", -1).Value;
            count.Value = legacy.Bind("Today", "Count", 0).Value;
            gameUi.Value = legacy.Bind("Game UI", "Enabled", false).Value;
            logger.LogInfo("Imported settings from " + LegacyGuid + ".cfg.");
        }
        catch (Exception ex)
        {
            logger.LogWarning("Could not import legacy settings: " + ex.Message);
        }
    }

    public void ToggleGameUi()
    {
        gameUi.Value = !gameUi.Value;
        config.Save();
    }

    public void SaveToday()
    {
        date.Value = Today.Date;
        lastTotal.Value = Today.LastTotal;
        count.Value = Today.Count;
        config.Save();
    }
}
