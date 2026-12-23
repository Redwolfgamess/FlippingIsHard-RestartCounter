using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace RestartCounter;

/// <summary>Owns BepInEx configuration entries and persists counter transitions.</summary>
internal sealed class CounterSettings
{
    private const string LegacyGuid = "local.restartcounter.fih";
    private readonly ConfigFile config;
    private readonly ConfigEntry<string> date;
    private readonly ConfigEntry<int> lastTotal;
    private readonly ConfigEntry<int> count;
    private readonly ConfigEntry<bool> gameUi;
    private readonly ConfigEntry<string> textTemplate;
    private readonly ConfigEntry<string> header;

    public TodayCounter Today { get; }
    public bool GameUiEnabled => gameUi.Value;
    public string TextTemplate => textTemplate.Value ?? CounterText.DefaultTemplate;
    public string Header => string.IsNullOrWhiteSpace(header.Value) ? "" : header.Value;
    public HotkeyBinding ResetBinding { get; }
    public HotkeyBinding ToggleBinding { get; }

    public CounterSettings(ConfigFile config, ManualLogSource logger)
    {
        this.config = config;
        // Batch related entry changes into one explicit save.
        config.SaveOnConfigSet = false;
        date = config.Bind("Today", "Date", "", "Local calendar date.");
        lastTotal = config.Bind("Today", "LastTotal", -1, "Last observed game restart total.");
        count = config.Bind("Today", "Count", 0, "Restarts observed today.");
        gameUi = config.Bind("Game UI", "Enabled", false,
            "Show the restart counter in game. Toggle with the configured keybind.");
        textTemplate = config.Bind("Display", "TextTemplate", CounterText.DefaultTemplate,
            "Counter text. Use {today} for today's count and {total} for the lifetime count.");
        header = config.Bind("Display", "Header", "",
            "Optional heading above the counter. Supports {today} and {total}. Leave blank to hide.");
        var resetKey = config.Bind("Keybinds", "ResetToday", "Ctrl+K",
            "Reset today's count. Use modifiers and one key, or None to disable.");
        var toggleKey = config.Bind("Keybinds", "ToggleGameUI", "Ctrl+Shift+K",
            "Toggle the in-game counter. Use modifiers and one key, or None to disable.");
        ResetBinding = ParseBinding(resetKey.Value, "Ctrl+K", "ResetToday", logger);
        var toggle = ParseBinding(toggleKey.Value, "Ctrl+Shift+K", "ToggleGameUI", logger);
        if (ResetBinding.Enabled && toggle.Enabled && ResetBinding.Key == toggle.Key && ResetBinding.Modifiers == toggle.Modifiers)
        {
            logger.LogWarning("ResetToday and ToggleGameUI use the same keybind. ToggleGameUI is disabled.");
            toggle = default;
        }
        ToggleBinding = toggle;

        // Import only while the new values are at their defaults to preserve newer settings.
        if (date.Value == "" && lastTotal.Value == -1 && count.Value == 0 && !gameUi.Value)
            ImportLegacyConfig(logger);

        Today = new TodayCounter(date.Value, lastTotal.Value, count.Value);
        config.Save();
    }

    private static HotkeyBinding ParseBinding(string value, string fallback, string name, ManualLogSource logger)
    {
        if (HotkeyBinding.TryParse(value, out var binding)) return binding;
        logger.LogWarning("Invalid " + name + " keybind '" + value + "'. Using " + fallback + ".");
        HotkeyBinding.TryParse(fallback, out binding);
        return binding;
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
