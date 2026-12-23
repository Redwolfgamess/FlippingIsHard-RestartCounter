using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Object = UnityEngine.Object;

namespace RestartCounter;

/// <summary>Initializes the plugin services and registers the Unity update component.</summary>
[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
public sealed class RestartCounterPlugin : BasePlugin
{
    private static int nextGeneration;
    private static int activeGeneration;
    private int ownedGeneration;
    private bool ownsServices;
    private RestartCounterBehaviour behaviour;

    internal static ManualLogSource Logger { get; private set; }
    internal static CounterSettings Settings { get; private set; }
    internal static OverlayServer Server { get; private set; }
    internal static HotkeyMonitor Hotkey { get; private set; }

    public override void Load()
    {
        if (activeGeneration != 0) throw new InvalidOperationException("Restart Counter is already loaded.");
        ownsServices = true;
        Logger = Log;
        try
        {
            Settings = new CounterSettings(Config, Log);
            Hotkey = new HotkeyMonitor(Settings.ResetBinding, Settings.ToggleBinding);

            // The in-game UI and counter can still run if another process occupies the OBS port.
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

            behaviour = AddComponent<RestartCounterBehaviour>();
            ownedGeneration = ++nextGeneration;
            activeGeneration = ownedGeneration;
            behaviour.Initialize(ownedGeneration);
            Log.LogInfo("Restart Counter " + PluginInfo.Version + " loaded. Shortcuts are configured in [Keybinds].");
        }
        catch
        {
            Unload();
            throw;
        }
    }

    public override bool Unload()
    {
        if (!ownsServices) return true;
        ownsServices = false;
        // Unity component destruction is deferred. Invalidate ownership first so an old
        // OnDestroy callback cannot dispose services created by a subsequent Load.
        if (ownedGeneration != 0 && activeGeneration != ownedGeneration)
        {
            behaviour = null;
            ownedGeneration = 0;
            return true;
        }
        activeGeneration = 0;
        ownedGeneration = 0;
        var component = behaviour;
        behaviour = null;
        bool success = true;
        try
        {
            if (component != null)
            {
                component.enabled = false;
                try { component.Shutdown(); }
                finally { Object.Destroy(component); } // The BepInEx manager GameObject is shared.
            }
        }
        catch (Exception ex) { success = false; Log.LogError("Could not remove the counter component: " + ex); }

        try { DisposeServices(); }
        catch (Exception ex) { success = false; Log.LogError("Could not stop counter services: " + ex); }
        if (success) Log.LogInfo("Restart Counter unloaded.");
        Logger = null;
        return success;
    }

    internal static void OnBehaviourDestroyed(int generation)
    {
        if (generation == 0 || generation != activeGeneration) return;
        activeGeneration = 0;
        try { DisposeServices(); }
        catch (Exception ex) { Logger?.LogError("Could not stop counter services: " + ex); }
        finally { Logger = null; }
    }

    private static void DisposeServices()
    {
        var hotkey = Hotkey;
        var server = Server;
        Hotkey = null;
        Server = null;
        Settings = null;
        try { hotkey?.Dispose(); }
        finally { server?.Dispose(); }
    }
}
