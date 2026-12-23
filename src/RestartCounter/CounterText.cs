using System.Globalization;

namespace RestartCounter;

/// <summary>Formats the shared text used by the Unity and browser displays.</summary>
internal static class CounterText
{
    public const string DefaultTemplate = "Restarts | Today: {today} | Total: {total}";
    public const float HeaderScale = 1.25f;

    public static string Format(string template, int today, int? total)
    {
        // Literal replacements leave unrelated braces untouched in user-provided text.
        return template.Replace("{today}", today.ToString(CultureInfo.InvariantCulture))
            .Replace("{total}", total?.ToString(CultureInfo.InvariantCulture) ?? "—");
    }

    public static string RequiredCharacters(string template, string header = "")
    {
        // Capture every possible digit so count changes do not require a new atlas.
        return (template + header).Replace("{today}", "0123456789").Replace("{total}", "0123456789—");
    }
}
