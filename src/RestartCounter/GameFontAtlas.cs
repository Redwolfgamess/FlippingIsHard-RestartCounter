using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RestartCounter;

/// <summary>Captures the timer's TextMeshPro glyphs for the browser overlay.</summary>
// Unity objects are accessed only from the main thread. The server receives a managed snapshot.
internal sealed class GameFontAtlas : IDisposable
{
    private TMP_FontAsset lastFont;
    private bool lastBold;
    private string lastTemplate;
    private string lastHeader;
    private float nextAttempt;
    private bool warned;
    private int generation;
    private string failureReason;
    private readonly ConcurrentQueue<CaptureResult> results = new ConcurrentQueue<CaptureResult>();
    private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    private readonly List<Task> workers = new List<Task>();
    private bool disposed;

    private sealed class RawAtlas
    {
        public readonly int Width, Height;
        public readonly byte[] Pixels;
        public readonly string Json;

        public RawAtlas(int width, int height, byte[] pixels, string json)
        {
            Width = width;
            Height = height;
            Pixels = pixels;
            Json = json;
        }
    }

    private sealed class CaptureResult
    {
        public readonly int Generation;
        public readonly FontAtlasSnapshot Snapshot;
        public readonly string Error;

        public CaptureResult(int generation, FontAtlasSnapshot snapshot, string error)
        {
            Generation = generation;
            Snapshot = snapshot;
            Error = error;
        }
    }

    public void Update(TMP_FontAsset font, bool bold, string template, string header, float now, OverlayServer server)
    {
        if (disposed) return;
        workers.RemoveAll(IsCompleted);
        if (font == null)
        {
            if (!ReferenceEquals(lastFont, null))
            {
                generation++;
                server.SetFontAtlas(null);
                server.SetFontCaptureStatus("Waiting for the timer font");
            }
            lastFont = null;
            nextAttempt = 0;
            return;
        }

        if (font != lastFont || bold != lastBold || template != lastTemplate || header != lastHeader)
        {
            generation++;
            lastFont = font;
            lastBold = bold;
            lastTemplate = template;
            lastHeader = header;
            nextAttempt = 0;
            warned = false;
            server.SetFontAtlas(null);
            server.SetFontCaptureStatus("Capturing timer font");
        }

        // A previous compression task may finish after the font or template has changed.
        while (results.TryDequeue(out var result))
        {
            if (result.Generation != generation) continue;
            if (result.Snapshot != null)
            {
                server.SetFontAtlas(result.Snapshot);
                server.SetFontCaptureStatus("Captured");
                RestartCounterPlugin.Logger?.LogInfo("Captured the timer font atlas for the OBS overlay.");
            }
            else
            {
                nextAttempt = now + 10f;
                server.SetFontCaptureStatus("PNG encoding failed; see BepInEx log");
                if (!warned)
                {
                    warned = true;
                    RestartCounterPlugin.Logger?.LogWarning("Could not encode the game font atlas: " + result.Error);
                }
            }
        }

        if (now < nextAttempt) return;
        // Retry if the font atlas has not finished loading yet.
        nextAttempt = now + 10f;
        try
        {
            var raw = Capture(font, bold, CounterText.RequiredCharacters(template, header));
            if (raw != null)
            {
                nextAttempt = float.PositiveInfinity;
                server.SetFontCaptureStatus("Encoding font atlas");
                int currentGeneration = generation;
                // Compression touches managed pixels only, keeping it off Unity's main thread.
                CancellationToken token = lifetime.Token;
                workers.Add(Task.Run(() =>
                {
                    try
                    {
                        byte[] png = RgbaPngEncoder.Encode(raw.Width, raw.Height, raw.Pixels, token);
                        results.Enqueue(new CaptureResult(currentGeneration, new FontAtlasSnapshot(png, raw.Json), null));
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                    catch (Exception ex) { results.Enqueue(new CaptureResult(currentGeneration, null, ex.ToString())); }
                }));
            }
            else
            {
                server.SetFontCaptureStatus(failureReason ?? "Font atlas unavailable");
                if (!warned)
                {
                    warned = true;
                    RestartCounterPlugin.Logger?.LogWarning("Timer font atlas unavailable: " + failureReason);
                }
            }
        }
        catch (Exception ex)
        {
            server.SetFontCaptureStatus("Capture failed; see BepInEx log");
            if (!warned)
            {
                warned = true;
                RestartCounterPlugin.Logger?.LogWarning("Could not capture the game font atlas: " + ex);
            }
        }
    }

    private static bool IsCompleted(Task task) => task.IsCompleted;

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        lifetime.Cancel();
        try
        {
            if (!Task.WaitAll(workers.ToArray(), 1000))
                throw new TimeoutException("Font encoding did not stop in time.");
        }
        finally
        {
            lifetime.Dispose();
            workers.Clear();
            while (results.TryDequeue(out _)) { }
        }
    }

    private RawAtlas Fail(string reason)
    {
        failureReason = reason;
        return null;
    }

    private RawAtlas Capture(TMP_FontAsset font, bool bold, string characters)
    {
        failureReason = null;
        var texture = font.atlasTexture;
        var lookup = font.characterLookupTable;
        float pointSize = font.faceInfo.pointSize;
        if (texture == null || lookup == null || pointSize <= 0)
            return Fail("Font texture or character data is not ready");
        if (texture.width <= 0 || texture.height <= 0 || texture.width > 2048 || texture.height > 2048)
            return Fail("Font atlas dimensions are unsupported");

        var glyphs = new Dictionary<string, object>();
        var seen = new HashSet<int>();
        foreach (var character in characters.EnumerateRunes())
        {
            if (!seen.Add(character.Value)) continue;
            string key = character.ToString();
            if (!lookup.TryGetValue((uint)character.Value, out TMP_Character entry) || entry == null || entry.glyph == null)
            {
                if (character.Value == ' ')
                {
                    glyphs[" "] = new { x = 0, y = 0, width = 0, height = 0,
                        bearingX = 0f, bearingY = 0f, advance = pointSize * 0.25f, scale = 1f };
                    continue;
                }
                // A missing em dash can use the browser fallback when the total is unavailable.
                if (character.Value == '—') continue;
                return Fail("Missing glyph: " + key);
            }

            var glyph = entry.glyph;
            if (glyph.atlasIndex != 0) return Fail("A required glyph uses another atlas page");
            var rect = glyph.glyphRect;
            var metrics = glyph.metrics;
            if (rect.x < 0 || rect.y < 0 || rect.width < 0 || rect.height < 0 ||
                rect.x + rect.width > texture.width || rect.y + rect.height > texture.height)
                return Fail("A glyph lies outside the atlas");

            glyphs[key] = new
            {
                x = rect.x, y = texture.height - rect.y - rect.height,
                width = rect.width, height = rect.height,
                bearingX = metrics.horizontalBearingX, bearingY = metrics.horizontalBearingY,
                advance = metrics.horizontalAdvance,
                scale = glyph.scale > 0 && entry.scale > 0 ? glyph.scale * entry.scale : 1f
            };
        }

        // TextMeshPro's atlas is often GPU-only. Read it through a temporary render texture.
        var previous = RenderTexture.active;
        RenderTexture target = null;
        Texture2D readable = null;
        try
        {
            target = RenderTexture.GetTemporary(texture.width, texture.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            readable = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false, true);
            readable.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0, false);
            // GetRawTextureData returns an IL2CPP byte array directly. Unity's EncodeToPNG
            // binding uses a blittable-array wrapper that fails on some IL2CPP runtimes.
            var bytes = readable.GetRawTextureData();
            if (bytes == null || bytes.Length == 0) return Fail("Texture readback returned no pixels");
            if (bytes.Length != checked(texture.width * texture.height * 4))
                return Fail("Texture readback returned an unexpected pixel format");
            var pixels = new byte[bytes.Length];
            bytes.CopyTo(pixels, 0);

            // TextMeshPro SDF render modes contain distance values in the atlas.
            string mode = font.atlasRenderMode.ToString();
            bool sdf = mode.StartsWith("SDF", StringComparison.Ordinal) ||
                       mode.StartsWith("SDFAA", StringComparison.Ordinal);
            string json = JsonSerializer.Serialize(new
            {
                width = texture.width, height = texture.height, pointSize,
                faceScale = font.faceInfo.scale > 0 ? font.faceInfo.scale : 1f, sdf, bold, glyphs
            });
            return new RawAtlas(texture.width, texture.height, pixels, json);
        }
        finally
        {
            RenderTexture.active = previous;
            if (target != null) RenderTexture.ReleaseTemporary(target);
            if (readable != null) Object.Destroy(readable);
        }
    }
}
