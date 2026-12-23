using System.Threading;

namespace RestartCounter;

/// <summary>Managed atlas data that HTTP workers can serve without touching Unity objects.</summary>
internal sealed class FontAtlasSnapshot
{
    private static int nextVersion;

    public int Version { get; }
    public byte[] Png { get; }
    public string Json { get; }

    public FontAtlasSnapshot(byte[] png, string json)
    {
        // Distinct versions let the browser discard an atlas when the timer font changes.
        Version = Interlocked.Increment(ref nextVersion);
        Png = png;
        Json = json;
    }
}
