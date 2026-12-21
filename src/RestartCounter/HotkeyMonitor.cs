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

internal sealed class HotkeyMonitor : IDisposable
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private volatile bool stopped;
    private int requested;

    // Poll outside Unity's update loop so shortcuts also work when the game loses focus.
    // Only action flags cross the thread boundary; Unity objects remain on the main thread.
    public HotkeyMonitor() => _ = Task.Run(Poll);

    internal static HotkeyAction Detect(bool ctrl, bool shift, bool k, ref bool previous)
    {
        // Trigger on the chord's rising edge, including when Shift is released before K.
        bool chord = ctrl && k;
        HotkeyAction action = chord && !previous
            ? (shift ? HotkeyAction.ToggleGameUI : HotkeyAction.Reset)
            : HotkeyAction.None;
        previous = chord;
        return action;
    }

    private void Poll()
    {
        bool previous = false;
        while (!stopped)
        {
            bool ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
            bool k = (GetAsyncKeyState(0x4B) & 0x8000) != 0;
            bool shift = ctrl && k && (GetAsyncKeyState(0x10) & 0x8000) != 0;
            var action = Detect(ctrl, shift, k, ref previous);
            if (action != HotkeyAction.None) Interlocked.Or(ref requested, (int)action);
            Thread.Sleep(25);
        }
    }

    public HotkeyAction Consume() => (HotkeyAction)Interlocked.Exchange(ref requested, 0);
    public void Dispose() => stopped = true;
}
