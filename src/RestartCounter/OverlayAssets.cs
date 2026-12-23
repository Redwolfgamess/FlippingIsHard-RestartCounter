using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace RestartCounter;

/// <summary>One consistent set of browser assets and the revision that identifies it.</summary>
internal sealed class OverlayAssetSnapshot
{
    public string Revision { get; }
    public byte[] Html { get; }
    public byte[] Script { get; }
    public byte[] RefreshScript { get; }
    public byte[] Font { get; }
    public string FontContentType { get; }

    public OverlayAssetSnapshot(string revision, byte[] html, byte[] script, byte[] refreshScript,
        byte[] font, string fontContentType)
    {
        Revision = revision;
        Html = html;
        Script = script;
        RefreshScript = refreshScript;
        Font = font;
        FontContentType = fontContentType;
    }
}

/// <summary>Watches optional overrides and publishes updated asset snapshots.</summary>
internal sealed class OverlayAssets : IDisposable
{
    private readonly string folder;
    private readonly byte[] defaultHtml;
    private readonly byte[] script;
    private readonly byte[] refreshScript;
    private readonly object gate = new object();
    private readonly Timer debounce;
    private readonly FileSystemWatcher watcher;
    private readonly FileSystemEventHandler fileChanged;
    private readonly RenamedEventHandler fileRenamed;
    // Readers can serve the previous snapshot while the watcher builds its replacement.
    private volatile OverlayAssetSnapshot current;
    private bool disposed;

    public OverlayAssetSnapshot Current => current;

    public OverlayAssets(string folder)
    {
        this.folder = folder;
        defaultHtml = ReadResource("RestartCounter.overlay.html");
        script = ReadResource("RestartCounter.overlay.js");
        refreshScript = ReadResource("RestartCounter.overlay-refresh.js");
        current = Build();
        debounce = new Timer(OnReloadTimer, null, Timeout.Infinite, Timeout.Infinite);
        watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
        fileChanged = OnFileChanged;
        fileRenamed = OnFileRenamed;
        watcher.Changed += fileChanged;
        watcher.Created += fileChanged;
        watcher.Deleted += fileChanged;
        watcher.Renamed += fileRenamed;
        watcher.EnableRaisingEvents = true;
    }

    private static byte[] ReadResource(string name)
    {
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (resource == null) throw new InvalidOperationException("Missing embedded resource: " + name);
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static bool IsOverlayFile(string name) =>
        string.Equals(name, "overlay.html", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "overlay-font.woff2", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "overlay-font.ttf", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "overlay-font.otf", StringComparison.OrdinalIgnoreCase);

    private void OnFileChanged(object sender, FileSystemEventArgs args)
    {
        if (IsOverlayFile(args.Name)) ScheduleReload();
    }

    private void OnFileRenamed(object sender, RenamedEventArgs args)
    {
        if (IsOverlayFile(args.Name) || IsOverlayFile(args.OldName)) ScheduleReload();
    }

    private void ScheduleReload()
    {
        // Editors often emit several events for one save. Restart the debounce timer each time.
        lock (gate)
            if (!disposed) debounce.Change(500, Timeout.Infinite);
    }

    private void OnReloadTimer(object state) => ReloadFromWatcher();

    private void ReloadFromWatcher()
    {
        lock (gate)
        {
            if (disposed) return;
            try { current = Build(); }
            // Editors can hold a file open while saving. Retry after the save completes.
            catch (IOException) { debounce.Change(1000, Timeout.Infinite); }
            catch (UnauthorizedAccessException) { debounce.Change(1000, Timeout.Infinite); }
        }
    }

    private OverlayAssetSnapshot Build()
    {
        string customHtml = Path.Combine(folder, "overlay.html");
        byte[] html = File.Exists(customHtml) ? File.ReadAllBytes(customHtml) : defaultHtml;
        byte[] font = null;
        string fontType = null;
        foreach (string extension in new[] { "woff2", "ttf", "otf" })
        {
            string path = Path.Combine(folder, "overlay-font." + extension);
            if (!File.Exists(path)) continue;
            font = File.ReadAllBytes(path);
            fontType = extension == "woff2" ? "font/woff2" : extension == "otf" ? "font/otf" : "font/ttf";
            break;
        }

        // Length-prefix each input to distinguish different file boundaries in the hash.
        // The revision also includes local overrides, so their edits invalidate the browser page.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (byte[] part in new[] { Encoding.UTF8.GetBytes(PluginInfo.Version), html, script, refreshScript,
            Encoding.UTF8.GetBytes(fontType ?? ""), font ?? Array.Empty<byte>() })
        {
            hash.AppendData(BitConverter.GetBytes(part.Length));
            hash.AppendData(part);
        }
        string revision = Convert.ToHexString(hash.GetHashAndReset()).Substring(0, 16).ToLowerInvariant();
        string document = Encoding.UTF8.GetString(html).Replace("src=\"/overlay.js\"", "src=\"/overlay.js?v=" + revision + "\"");
        string bootstrap = "<script src=\"/overlay-refresh.js?v=" + revision + "\" data-revision=\"" + revision + "\"></script>";
        int bodyEnd = document.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        document = bodyEnd >= 0 ? document.Insert(bodyEnd, bootstrap) : document + bootstrap;
        return new OverlayAssetSnapshot(revision, Encoding.UTF8.GetBytes(document), script, refreshScript, font, fontType);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            debounce.Dispose();
        }
        watcher.EnableRaisingEvents = false;
        watcher.Changed -= fileChanged;
        watcher.Created -= fileChanged;
        watcher.Deleted -= fileChanged;
        watcher.Renamed -= fileRenamed;
        watcher.Dispose();
    }
}
