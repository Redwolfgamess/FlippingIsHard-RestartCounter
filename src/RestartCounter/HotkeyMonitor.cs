using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace RestartCounter;

[Flags]
internal enum HotkeyAction
{
    None = 0,
    Reset = 1,
    ToggleGameUI = 2
}

/// <summary>Polls global Windows key state and queues actions for the Unity thread.</summary>
internal sealed class HotkeyMonitor : IDisposable
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private static readonly Func<int, bool> KeyIsDown = IsDown;
    private readonly HotkeyDetector detector;
    private readonly Task pollTask;
    private volatile bool stopped;
    private int requested;

    // Poll outside Unity's update loop so shortcuts also work when the game loses focus.
    // Only action flags cross the thread boundary; Unity objects remain on the main thread.
    public HotkeyMonitor(HotkeyBinding reset, HotkeyBinding toggle)
    {
        detector = new HotkeyDetector(reset, toggle);
        if (reset.Enabled || toggle.Enabled) pollTask = Task.Run(Poll);
    }

    private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private static HotkeyModifiers ReadModifiers()
    {
        HotkeyModifiers modifiers = HotkeyModifiers.None;
        if (IsDown(0x11)) modifiers |= HotkeyModifiers.Ctrl;
        if (IsDown(0x10)) modifiers |= HotkeyModifiers.Shift;
        if (IsDown(0x12)) modifiers |= HotkeyModifiers.Alt;
        if (IsDown(0x5B) || IsDown(0x5C)) modifiers |= HotkeyModifiers.Win;
        return modifiers;
    }

    private void Poll()
    {
        while (!stopped)
        {
            var action = detector.Sample(ReadModifiers(), KeyIsDown);
            if (action != HotkeyAction.None) Interlocked.Or(ref requested, (int)action);
            Thread.Sleep(25);
        }
    }

    // Exchange clears the pending flags atomically while the polling task may be setting them.
    public HotkeyAction Consume() => (HotkeyAction)Interlocked.Exchange(ref requested, 0);
    public void Dispose()
    {
        stopped = true;
        if (pollTask != null && !pollTask.Wait(500))
            throw new TimeoutException("Keyboard polling did not stop in time.");
    }
}
