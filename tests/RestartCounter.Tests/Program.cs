using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;
using RestartCounter;

internal static class Program
{
    private static async Task Main()
    {
        TestCounter();
        TestHotkeys();
        await TestOverlay();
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
        bool previous = false;
        Equal(HotkeyAction.ToggleGameUI, HotkeyMonitor.Detect(true, true, true, ref previous), "Toggle chord");
        Equal(HotkeyAction.None, HotkeyMonitor.Detect(true, false, true, ref previous), "Shift release does not reset");
        HotkeyMonitor.Detect(false, false, false, ref previous);
        Equal(HotkeyAction.Reset, HotkeyMonitor.Detect(true, false, true, ref previous), "Reset chord");
        Equal(HotkeyAction.None, HotkeyMonitor.Detect(true, false, true, ref previous), "Held chord does not repeat");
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
        server.SetState(true, 3, 42, 3.7f, "Test Font");
        using var state = JsonDocument.Parse(await client.GetStringAsync(endpoint + "/state"));
        Equal(true, state.RootElement.GetProperty("visible").GetBoolean(), "Visible state");
        Equal(3, state.RootElement.GetProperty("todayCount").GetInt32(), "Today state");
        Equal(42, state.RootElement.GetProperty("totalCount").GetInt32(), "Total state");

        using var page = await client.GetAsync(endpoint + "/");
        Equal("null", page.Headers.GetValues("Access-Control-Allow-Origin").Single(), "OBS origin header");
        Equal(true, (await page.Content.ReadAsStringAsync()).Contains("Restarts Today - "), "Embedded overlay");
        using var missing = await client.GetAsync(endpoint + "/missing");
        Equal(HttpStatusCode.NotFound, missing.StatusCode, "Unknown route");
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint + "/state");
        request.Headers.Host = "example.com";
        using var forbidden = await client.SendAsync(request);
        Equal(HttpStatusCode.Forbidden, forbidden.StatusCode, "Unexpected host");

        server.SetState(false, 0, null, 3.7f, "");
        using var hidden = JsonDocument.Parse(await client.GetStringAsync(endpoint + "/state"));
        Equal(false, hidden.RootElement.GetProperty("visible").GetBoolean(), "Hidden state");
        Equal(JsonValueKind.Null, hidden.RootElement.GetProperty("totalCount").ValueKind, "Unavailable total");
    }
}
