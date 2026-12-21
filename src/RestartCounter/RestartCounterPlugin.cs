using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace RestartCounter;

[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
public sealed class RestartCounterPlugin : BasePlugin
{
    internal static ManualLogSource Logger { get; private set; }
    internal static CounterSettings Settings { get; private set; }
    internal static OverlayServer Server { get; private set; }
    internal static HotkeyMonitor Hotkey { get; private set; }

    public override void Load()
    {
        Logger = Log;
        Settings = new CounterSettings(Config, Log);
        Hotkey = new HotkeyMonitor();

        try
        {
            string folder = Path.GetDirectoryName(typeof(RestartCounterPlugin).Assembly.Location);
            Server = new OverlayServer(folder);
            Server.Start();
            Log.LogInfo("OBS overlay server listening at http://127.0.0.1:17864/");
        }
        catch (Exception ex)
        {
            Server?.Dispose();
            Server = null;
            Log.LogError("OBS overlay server could not start: " + ex.Message);
        }

        AddComponent<RestartCounterBehaviour>();
        Log.LogInfo("Restart Counter " + PluginInfo.Version + " loaded. Ctrl+K resets today; Ctrl+Shift+K toggles game UI.");
    }

    internal static void DisposeServices()
    {
        Hotkey?.Dispose();
        Hotkey = null;
        Server?.Dispose();
        Server = null;
    }
}
