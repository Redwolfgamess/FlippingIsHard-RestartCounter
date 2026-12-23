using System;
using EHS;
using EHS.Bootstraps;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RestartCounter;

/// <summary>Reads Unity state on the main thread and publishes it to the counter and overlay.</summary>
public sealed class RestartCounterBehaviour : MonoBehaviour
{
    public RestartCounterBehaviour(IntPtr pointer) : base(pointer) { }

    private PostBootstrapGame game;
    private TimerView timer;
    private StatsManager manager;
    private float nextCheck;
    private float nextFind;
    // Retain the last valid total for display while the game temporarily reports no stat.
    private int? totalCount;
    private float fontVh = 3.7f;
    private string fontName = "";
    private bool lastVisible;
    private string lastError;
    private GameOverlay gameOverlay;
    private readonly GameFontAtlas gameFontAtlas = new GameFontAtlas();
    private int ownerGeneration;
    private bool stopped;

    [HideFromIl2Cpp]
    internal void Initialize(int generation) => ownerGeneration = generation;

    public void Update()
    {
        if (stopped) return;
        HotkeyAction actions = RestartCounterPlugin.Hotkey?.Consume() ?? HotkeyAction.None;
        bool reset = (actions & HotkeyAction.Reset) != 0;
        bool toggle = (actions & HotkeyAction.ToggleGameUI) != 0;
        var settings = RestartCounterPlugin.Settings;

        if (toggle) ToggleGameUi(settings);

        // Consume shortcuts every frame, but sample game state at most twice per second.
        float now = Time.realtimeSinceStartup;
        if (!reset && !toggle && now < nextCheck) return;
        nextCheck = now + 0.5f;
        if (now >= nextFind)
        {
            // Scene searches are expensive; retry periodically as objects appear or are destroyed.
            nextFind = now + 1.5f;
            FindGameObjects();
        }

        bool visible = IsGameVisible();
        int? freshTotal = ReadTotal();
        UpdateToday(settings, freshTotal, reset);
        TextMeshProUGUI timerText = ReadTimerStyle(visible, now);
        string displayText = CounterText.Format(settings.TextTemplate, settings.Today.Count, totalCount);
        string displayHeader = CounterText.Format(settings.Header, settings.Today.Count, totalCount);
        UpdateGameOverlay(settings, visible, timerText, displayText, displayHeader);
        RestartCounterPlugin.Server?.SetState(visible, settings.Today.Count, totalCount, fontVh, fontName, displayText, displayHeader);

        if (visible != lastVisible)
        {
            lastVisible = visible;
            RestartCounterPlugin.Logger?.LogInfo(visible ? "OBS counter visible." : "OBS counter hidden.");
        }
    }

    // The injected component exposes Unity callbacks to IL2CPP. Hide managed helpers
    // whose parameters or return types cannot be represented in the game domain.
    [HideFromIl2Cpp]
    private void ToggleGameUi(CounterSettings settings)
    {
        try
        {
            settings.ToggleGameUi();
            RestartCounterPlugin.Logger?.LogInfo("Game UI " + (settings.GameUiEnabled ? "enabled." : "disabled."));
        }
        catch (Exception ex) { Error("Game UI setting", ex); }
    }

    [HideFromIl2Cpp]
    private void FindGameObjects()
    {
        try
        {
            if (game == null || !game.isActiveAndEnabled)
            {
                var found = Object.FindObjectOfType(Il2CppType.Of<PostBootstrapGame>());
                game = found == null ? null : found.TryCast<PostBootstrapGame>();
            }
            if (timer == null)
            {
                var found = Object.FindObjectOfType(Il2CppType.Of<TimerView>(), true);
                timer = found == null ? null : found.TryCast<TimerView>();
            }
            if (manager == null)
            {
                var found = Object.FindObjectOfType(Il2CppType.Of<StatsManager>(), true);
                manager = found == null ? null : found.TryCast<StatsManager>();
            }
        }
        catch (Exception ex) { Error("Object lookup", ex); }
    }

    [HideFromIl2Cpp]
    private bool IsGameVisible()
    {
        try
        {
            // The stats manager can exist in the lobby before a run is ready.
            bool visible = game != null && game.isActiveAndEnabled &&
                           game.IsGameLoadCompleted && game.GameRefs != null;
            if (visible && game.GameRefs.StatsManager != null)
                manager = game.GameRefs.StatsManager;
            return visible;
        }
        catch (Exception ex) { Error("Game state", ex); return false; }
    }

    [HideFromIl2Cpp]
    private int? ReadTotal()
    {
        if (manager == null) return null;
        try
        {
            var snapshot = manager.GetTimesRestartedSnapshot();
            // Zero may mean the stat has not loaded; accept it only when marked available.
            bool available = snapshot.Current > 0 ||
                             manager.IsStatAvailable(StatsManager.StatType.TimesRestarted);
            if (available && snapshot.Current >= 0)
                return totalCount = snapshot.Current;
        }
        catch (Exception ex) { Error("Restart stat", ex); }
        return null;
    }

    [HideFromIl2Cpp]
    private void UpdateToday(CounterSettings settings, int? freshTotal, bool reset)
    {
        try
        {
            bool changed;
            if (reset)
            {
                settings.Today.Reset(freshTotal, DateTime.Now);
                changed = true;
                RestartCounterPlugin.Logger?.LogInfo("Today's restart count reset.");
            }
            else changed = settings.Today.Observe(freshTotal, DateTime.Now);
            // Persist only transitions so the sampling loop does not write to disk twice a second.
            if (changed) settings.SaveToday();
        }
        catch (Exception ex) { Error("Today counter", ex); }
    }

    [HideFromIl2Cpp]
    private TextMeshProUGUI ReadTimerStyle(bool visible, float now)
    {
        if (timer == null) return null;
        try
        {
            var source = timer.timerText;
            if (source != null)
            {
                float scale = source.canvas == null ? 1f : source.canvas.scaleFactor;
                if (Screen.height > 0 && source.fontSize > 0 && scale > 0)
                    fontVh = Math.Max(1f, Math.Min(15f, 100f * source.fontSize * scale / Screen.height));
                if (source.font != null)
                    fontName = source.font.faceInfo.familyName ?? "";
                var server = RestartCounterPlugin.Server;
                if (visible && server != null && !server.HasCustomFont)
                    gameFontAtlas.Update(source.font, (source.fontStyle & FontStyles.Bold) != 0,
                        RestartCounterPlugin.Settings.TextTemplate, RestartCounterPlugin.Settings.Header, now, server);
            }
            return source;
        }
        catch (Exception ex) { Error("Timer style", ex); return null; }
    }

    [HideFromIl2Cpp]
    private void UpdateGameOverlay(CounterSettings settings, bool visible, TextMeshProUGUI timerText,
        string displayText, string displayHeader)
    {
        try
        {
            if (visible && settings.GameUiEnabled)
            {
                if (gameOverlay == null) gameOverlay = new GameOverlay();
                gameOverlay.Set(true, displayText, displayHeader, timerText);
            }
            else gameOverlay?.Set(false, null, null, null);
        }
        catch (Exception ex) { Error("Game UI", ex); }
    }

    [HideFromIl2Cpp]
    private void Error(string area, Exception ex)
    {
        string message = area + ": " + ex.GetType().Name + ": " + ex.Message;
        if (message == lastError) return;
        lastError = message;
        RestartCounterPlugin.Logger?.LogWarning(message);
    }

    [HideFromIl2Cpp]
    internal void Shutdown()
    {
        if (stopped) return;
        stopped = true;
        try { gameOverlay?.Dispose(); }
        finally
        {
            gameOverlay = null;
            gameFontAtlas.Dispose();
        }
    }

    public void OnDestroy()
    {
        try { Shutdown(); }
        finally { RestartCounterPlugin.OnBehaviourDestroyed(ownerGeneration); }
    }
}
