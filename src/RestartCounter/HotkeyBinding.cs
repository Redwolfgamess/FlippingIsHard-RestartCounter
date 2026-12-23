using System;
using System.Collections.Generic;
using System.Globalization;

namespace RestartCounter;

[Flags]
internal enum HotkeyModifiers
{
    None = 0,
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
    Win = 8
}

/// <summary>Parses a configured chord into a Windows virtual key and modifier mask.</summary>
internal readonly struct HotkeyBinding
{
    // Values are Windows virtual-key codes used by GetAsyncKeyState.
    private static readonly Dictionary<string, int> NamedKeys = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Backspace"] = 0x08, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["Return"] = 0x0D,
        ["Escape"] = 0x1B, ["Esc"] = 0x1B, ["Space"] = 0x20, ["PageUp"] = 0x21,
        ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24, ["Left"] = 0x25,
        ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["Insert"] = 0x2D,
        ["Delete"] = 0x2E, ["CapsLock"] = 0x14, ["NumLock"] = 0x90, ["ScrollLock"] = 0x91,
        ["Multiply"] = 0x6A, ["Add"] = 0x6B, ["Subtract"] = 0x6D, ["Decimal"] = 0x6E,
        ["Divide"] = 0x6F, ["Minus"] = 0xBD, ["Equals"] = 0xBB, ["Comma"] = 0xBC,
        ["Period"] = 0xBE, ["Slash"] = 0xBF, ["Backslash"] = 0xDC, ["Semicolon"] = 0xBA,
        ["Quote"] = 0xDE, ["Backtick"] = 0xC0, ["LeftBracket"] = 0xDB, ["RightBracket"] = 0xDD
    };

    public int Key { get; }
    public HotkeyModifiers Modifiers { get; }
    public bool Enabled => Key != 0;

    private HotkeyBinding(int key, HotkeyModifiers modifiers)
    {
        Key = key;
        Modifiers = modifiers;
    }

    public static bool TryParse(string text, out HotkeyBinding binding)
    {
        binding = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        // The default struct represents a disabled binding.
        if (text.Trim().Equals("None", StringComparison.OrdinalIgnoreCase)) return true;

        HotkeyModifiers modifiers = HotkeyModifiers.None;
        int key = 0;
        foreach (string part in text.Split('+'))
        {
            string token = part.Trim();
            HotkeyModifiers modifier = ParseModifier(token);
            if (modifier != HotkeyModifiers.None)
            {
                if ((modifiers & modifier) != 0) return false;
                modifiers |= modifier;
            }
            else
            {
                if (key != 0 || !TryParseKey(token, out key)) return false;
            }
        }
        if (key == 0) return false;
        binding = new HotkeyBinding(key, modifiers);
        return true;
    }

    private static HotkeyModifiers ParseModifier(string token)
    {
        if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || token.Equals("Control", StringComparison.OrdinalIgnoreCase)) return HotkeyModifiers.Ctrl;
        if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase)) return HotkeyModifiers.Shift;
        if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase)) return HotkeyModifiers.Alt;
        if (token.Equals("Win", StringComparison.OrdinalIgnoreCase) || token.Equals("Windows", StringComparison.OrdinalIgnoreCase)) return HotkeyModifiers.Win;
        return HotkeyModifiers.None;
    }

    private static bool TryParseKey(string token, out int key)
    {
        key = 0;
        string upper = token.ToUpperInvariant();
        if (upper.Length == 1 && ((upper[0] >= 'A' && upper[0] <= 'Z') || (upper[0] >= '0' && upper[0] <= '9')))
        {
            key = upper[0];
            return true;
        }
        if (upper.StartsWith("F", StringComparison.Ordinal) && int.TryParse(upper.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int function) && function >= 1 && function <= 24)
        {
            key = 0x6F + function;
            return true;
        }
        if (upper.StartsWith("NUMPAD", StringComparison.Ordinal) && int.TryParse(upper.Substring(6), NumberStyles.None, CultureInfo.InvariantCulture, out int digit) && digit >= 0 && digit <= 9)
        {
            key = 0x60 + digit;
            return true;
        }
        return NamedKeys.TryGetValue(token, out key);
    }
}
