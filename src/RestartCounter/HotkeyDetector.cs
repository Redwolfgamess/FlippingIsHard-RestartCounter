using System;
using System.Collections.Generic;

namespace RestartCounter;

/// <summary>Converts sampled key states into one action per primary-key press.</summary>
internal sealed class HotkeyDetector
{
    private readonly HotkeyBinding reset;
    private readonly HotkeyBinding toggle;
    private readonly HashSet<int> consumedKeys = new HashSet<int>();

    public HotkeyDetector(HotkeyBinding reset, HotkeyBinding toggle)
    {
        this.reset = reset;
        this.toggle = toggle;
    }

    public HotkeyAction Sample(HotkeyModifiers modifiers, Func<int, bool> isDown)
    {
        HotkeyAction actions = HotkeyAction.None;
        // Check a shared primary key once so overlapping chords share the same latch.
        if (reset.Enabled) actions |= CheckKey(reset.Key, modifiers, isDown);
        if (toggle.Enabled && toggle.Key != reset.Key) actions |= CheckKey(toggle.Key, modifiers, isDown);
        return actions;
    }

    private HotkeyAction CheckKey(int key, HotkeyModifiers modifiers, Func<int, bool> isDown)
    {
        if (!isDown(key))
        {
            consumedKeys.Remove(key);
            return HotkeyAction.None;
        }
        if (consumedKeys.Contains(key)) return HotkeyAction.None;

        HotkeyAction action = HotkeyAction.None;
        if (reset.Enabled && reset.Key == key && reset.Modifiers == modifiers) action |= HotkeyAction.Reset;
        if (toggle.Enabled && toggle.Key == key && toggle.Modifiers == modifiers) action |= HotkeyAction.ToggleGameUI;
        // Keep the primary key latched until release, even if a modifier is released first.
        if (action != HotkeyAction.None) consumedKeys.Add(key);
        return action;
    }
}
