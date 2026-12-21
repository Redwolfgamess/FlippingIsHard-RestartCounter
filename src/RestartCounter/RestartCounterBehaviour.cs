using System;
using EHS;
using EHS.Bootstraps;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RestartCounter;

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

    public void Update()
    {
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
        TextMeshProUGUI timerText = ReadTimerStyle();
        UpdateGameOverlay(settings, visible, timerText);
        RestartCounterPlugin.Server?.SetState(visible, settings.Today.Count, totalCount, fontVh, fontName);

        if (visible != lastVisible)
        {
            lastVisible = visible;
            RestartCounterPlugin.Logger?.LogInfo(visible ? "OBS counter visible." : "OBS counter hidden.");
        }
    }

    // These helpers use managed plugin types and stay outside the injected IL2CPP API.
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
            if (changed) settings.SaveToday();
        }
        catch (Exception ex) { Error("Today counter", ex); }
    }

    [HideFromIl2Cpp]
    private TextMeshProUGUI ReadTimerStyle()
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
            }
            return source;
        }
        catch (Exception ex) { Error("Timer style", ex); return null; }
    }

    [HideFromIl2Cpp]
    private void UpdateGameOverlay(CounterSettings settings, bool visible, TextMeshProUGUI timerText)
    {
        try
        {
            if (visible && settings.GameUiEnabled)
            {
                if (gameOverlay == null) gameOverlay = new GameOverlay();
                string text = "Restarts Today - " + settings.Today.Count + "/" +
                              (totalCount.HasValue ? totalCount.Value.ToString() : "—");
                gameOverlay.Set(true, text, timerText);
            }
            else gameOverlay?.Set(false, null, null);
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

    public void OnDestroy()
    {
        gameOverlay?.Dispose();
        gameOverlay = null;
        RestartCounterPlugin.DisposeServices();
    }
}
