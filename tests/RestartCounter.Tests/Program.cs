using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RestartCounter;

internal static class Program
{
    private static async Task Main()
    {
        TestCounter();
        TestHotkeys();
        TestText();
        TestPng();
        await TestOverlay();
        await TestServerRestart();
        await TestAssetRefresh();
        Console.WriteLine("All tests passed.");
    }

    private static void Equal<T>(T expected, T actual, string message)
    {
        if (!Equals(expected, actual))
            throw new InvalidOperationException($"{message}. Expected {expected}, got {actual}.");
    }

    private static void TestCounter()
    {
        var day = new DateTime(2026, 12, 21, 12, 0, 0);
        var counter = new TodayCounter("", -1, 0);
        counter.Observe(3130, day);
        Equal(0, counter.Count, "First observation sets the baseline");
        counter.Observe(3133, day);
        Equal(3, counter.Count, "Increments are counted");
        counter.Reset(3133, day);
        Equal(0, counter.Count, "Reset clears the count");
        counter.Observe(3135, day);
        counter.Observe(0, day);
        counter.Observe(3136, day);
        Equal(3, counter.Count, "Temporary decreases do not double-count");
        counter.Observe(3138, day.AddDays(1));
        Equal(0, counter.Count, "A new day resets the count");
        counter.Observe(3140, day.AddDays(1));
        Equal(2, counter.Count, "Counting continues on the new day");
        counter.Reset(null, day.AddDays(1));
        counter.Observe(4000, day.AddDays(1));
        Equal(0, counter.Count, "Reset without a total waits for a baseline");
    }

    private static void TestHotkeys()
    {
        Equal(true, HotkeyBinding.TryParse("Ctrl+K", out var reset), "Parse reset");
        Equal(true, HotkeyBinding.TryParse(" shift + control + k ", out var toggle), "Parse toggle");
        var detector = new HotkeyDetector(reset, toggle);
        var keys = new HashSet<int> { 'K' };
        Equal(HotkeyAction.ToggleGameUI, detector.Sample(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, keys.Contains), "Toggle chord");
        Equal(HotkeyAction.None, detector.Sample(HotkeyModifiers.Ctrl, keys.Contains), "Shift release does not reset");
        keys.Clear();
        detector.Sample(HotkeyModifiers.None, keys.Contains);
        keys.Add('K');
        Equal(HotkeyAction.Reset, detector.Sample(HotkeyModifiers.Ctrl, keys.Contains), "Reset chord");
        Equal(HotkeyAction.None, detector.Sample(HotkeyModifiers.Ctrl, keys.Contains), "Held chord does not repeat");

        Equal(true, HotkeyBinding.TryParse("Alt+F8", out var alternate), "Function key");
        Equal(0x77, alternate.Key, "Function key code");
        Equal(true, HotkeyBinding.TryParse("None", out var disabled), "Disabled binding");
        Equal(false, disabled.Enabled, "Disabled key");
        Equal(false, HotkeyBinding.TryParse("Ctrl+Ctrl+K", out _), "Duplicate modifier rejected");
        Equal(false, HotkeyBinding.TryParse("Ctrl+Unknown", out _), "Unknown key rejected");
        Equal(false, HotkeyBinding.TryParse("Ctrl+K+L", out _), "Multiple keys rejected");
        var custom = new HotkeyDetector(disabled, alternate);
        keys.Clear();
        keys.Add(0x77);
        Equal(HotkeyAction.ToggleGameUI, custom.Sample(HotkeyModifiers.Alt, keys.Contains), "Custom chord");
    }

    private static void TestPng()
    {
        // Two rows in Unity's bottom-up order.
        byte[] pixels = { 255, 0, 0, 255, 0, 255, 0, 128 };
        byte[] png = RgbaPngEncoder.Encode(1, 2, pixels);
        Equal(true, png.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }), "PNG signature");
        Equal(1, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), "PNG width");
        Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)), "PNG height");
        int offset = 8;
        using var compressed = new MemoryStream();
        while (offset < png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset, 4));
            string type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
            if (type == "IDAT") compressed.Write(png, offset + 8, length);
            offset += 12 + length;
        }
        compressed.Position = 0;
        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        zlib.CopyTo(decoded);
        Equal(true, decoded.ToArray().SequenceEqual(new byte[] { 0, 0, 255, 0, 128, 0, 255, 0, 0, 255 }),
            "PNG rows are top-down with RGBA preserved");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            RgbaPngEncoder.Encode(1, 2, pixels, cancelled.Token);
            throw new InvalidOperationException("Cancelled encoding should stop.");
        }
        catch (OperationCanceledException) { }
    }

    private static async Task TestServerRestart()
    {
        var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        int port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();
        using var first = new OverlayServer(AppContext.BaseDirectory, port);
        first.Start();
        using var partialRequest = new TcpClient();
        await partialRequest.ConnectAsync(IPAddress.Loopback, port);
        byte[] partial = Encoding.ASCII.GetBytes("GET /state HTTP/1.1\r\n");
        await partialRequest.GetStream().WriteAsync(partial);
        first.Dispose();
        first.Dispose();

        using var second = new OverlayServer(AppContext.BaseDirectory, port);
        second.Start();
        using var client = new HttpClient();
        using var state = JsonDocument.Parse(await client.GetStringAsync($"http://127.0.0.1:{port}/state"));
        Equal(false, state.RootElement.GetProperty("visible").GetBoolean(), "Restarted server serves fresh state");
    }

    private static void TestText()
    {
        Equal("Restarts | Today: 3 | Total: 42", CounterText.Format(CounterText.DefaultTemplate, 3, 42), "Default text");
        Equal("Today: 3 | Total: 42", CounterText.Format("Today: {today} | Total: {total}", 3, 42), "Custom text");
        Equal("3/—", CounterText.Format("{today}/{total}", 3, null), "Unavailable total");
        Equal("{unknown} 3 3", CounterText.Format("{unknown} {today} {today}", 3, 42), "Literal and repeated tokens");
        Equal("x0123456789/0123456789—", CounterText.RequiredCharacters("x{today}/{total}"), "Required glyphs");
        Equal("x0123456789Header 0123456789", CounterText.RequiredCharacters("x{today}", "Header {today}"),
            "Header glyphs");
    }

    private static async Task TestAssetRefresh()
    {
        string folder = Path.Combine(Path.GetTempPath(), "restart-counter-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string htmlPath = Path.Combine(folder, "overlay.html");
        string fontPath = Path.Combine(folder, "overlay-font.woff2");
        try
        {
            File.WriteAllText(htmlPath, "<html><body>First</body></html>");
            var reservation = new TcpListener(IPAddress.Loopback, 0);
            reservation.Start();
            int port = ((IPEndPoint)reservation.LocalEndpoint).Port;
            reservation.Stop();
            using var server = new OverlayServer(folder, port);
            server.Start();
            using var client = new HttpClient();
            string endpoint = $"http://127.0.0.1:{port}";
            string revision = await client.GetStringAsync(endpoint + "/overlay-revision");
            string html = await client.GetStringAsync(endpoint + "/");
            Equal(true, html.Contains("data-revision=\"" + revision + "\""), "Revision injected into custom HTML");
            Equal(true, html.Contains("/overlay-refresh.js"), "Refresh script injected");
            File.WriteAllText(htmlPath, "<html><body>Second</body></html>");
            string updated = revision;
            for (int i = 0; i < 60 && updated == revision; i++)
            {
                await Task.Delay(100);
                updated = await client.GetStringAsync(endpoint + "/overlay-revision");
            }
            Equal(false, updated == revision, "Custom HTML revision changes");
            Equal(true, (await client.GetStringAsync(endpoint + "/")).Contains("Second"), "Updated HTML served");
            File.WriteAllBytes(fontPath, new byte[] { 1, 2, 3 });
            string fontRevision = updated;
            for (int i = 0; i < 60 && fontRevision == updated; i++)
            {
                await Task.Delay(100);
                fontRevision = await client.GetStringAsync(endpoint + "/overlay-revision");
            }
            Equal(false, fontRevision == updated, "Custom font revision changes");
            Equal(true, (await client.GetByteArrayAsync(endpoint + "/font")).SequenceEqual(new byte[] { 1, 2, 3 }), "Updated font served");
        }
        finally
        {
            if (File.Exists(htmlPath)) File.Delete(htmlPath);
            if (File.Exists(fontPath)) File.Delete(fontPath);
            Directory.Delete(folder);
        }
    }

    private static async Task TestOverlay()
    {
        // Reserve an available loopback port for this test.
        var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        int port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();

        using var server = new OverlayServer(AppContext.BaseDirectory, port);
        server.Start();
        using var client = new HttpClient();
        client.DefaultRequestHeaders.Add("Origin", "null");
        string endpoint = $"http://127.0.0.1:{port}";
        server.SetState(true, 3, 42, 3.7f, "Test Font", "Today: 3 of 42", "Restart stats");
        using var state = JsonDocument.Parse(await client.GetStringAsync(endpoint + "/state"));
        Equal(true, state.RootElement.GetProperty("visible").GetBoolean(), "Visible state");
        Equal("Waiting for the timer font", state.RootElement.GetProperty("fontCaptureStatus").GetString(), "Capture status");
        Equal(3, state.RootElement.GetProperty("todayCount").GetInt32(), "Today state");
        Equal(42, state.RootElement.GetProperty("totalCount").GetInt32(), "Total state");
        Equal("Today: 3 of 42", state.RootElement.GetProperty("displayText").GetString(), "Custom display text");
        Equal("Restart stats", state.RootElement.GetProperty("displayHeader").GetString(), "Custom header");
        Equal(1.25f, state.RootElement.GetProperty("headerScale").GetSingle(), "Header scale");

        using var page = await client.GetAsync(endpoint + "/");
        Equal("null", page.Headers.GetValues("Access-Control-Allow-Origin").Single(), "OBS origin header");
        Equal(true, (await page.Content.ReadAsStringAsync()).Contains("/overlay.js"), "Embedded overlay");
        Equal(true, (await client.GetStringAsync(endpoint + "/overlay.js")).Contains("Restarts | Today: "), "Embedded script");

        var atlas = new FontAtlasSnapshot(new byte[] { 1, 2, 3 }, "{\"pointSize\":90}");
        server.SetFontAtlas(atlas);
        server.SetFontCaptureStatus("Captured");
        server.SetState(true, 3, 42, 3.7f, "Test Font", "Today: 3 of 42");
        using var atlasState = JsonDocument.Parse(await client.GetStringAsync(endpoint + "/state"));
        Equal(atlas.Version, atlasState.RootElement.GetProperty("fontAtlasVersion").GetInt32(), "Atlas version");
        Equal("Captured", atlasState.RootElement.GetProperty("fontCaptureStatus").GetString(), "Updated capture status");
        Equal(true, (await client.GetByteArrayAsync(endpoint + $"/font-atlas/{atlas.Version}.png"))
            .SequenceEqual(atlas.Png), "Atlas image");
        Equal(atlas.Json, await client.GetStringAsync(endpoint + $"/font-atlas/{atlas.Version}.json"), "Atlas metadata");
        server.SetFontAtlas(null);
        using var stale = await client.GetAsync(endpoint + $"/font-atlas/{atlas.Version}.png");
        Equal(HttpStatusCode.NotFound, stale.StatusCode, "Stale atlas");
        using var missing = await client.GetAsync(endpoint + "/missing");
        Equal(HttpStatusCode.NotFound, missing.StatusCode, "Unknown route");
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint + "/state");
        request.Headers.Host = "example.com";
        using var forbidden = await client.SendAsync(request);
        Equal(HttpStatusCode.Forbidden, forbidden.StatusCode, "Unexpected host");

        server.SetState(false, 0, null, 3.7f, "", "");
        using var hidden = JsonDocument.Parse(await client.GetStringAsync(endpoint + "/state"));
        Equal(false, hidden.RootElement.GetProperty("visible").GetBoolean(), "Hidden state");
        Equal(JsonValueKind.Null, hidden.RootElement.GetProperty("totalCount").ValueKind, "Unavailable total");
    }
}
