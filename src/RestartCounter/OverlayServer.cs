using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RestartCounter;

/// <summary>Serves overlay assets and managed state over a loopback TCP listener.</summary>
internal sealed class OverlayServer : IDisposable
{
    private readonly int port;
    private readonly OverlayAssets assets;
    private readonly TcpListener listener;
    private readonly ConcurrentDictionary<TcpClient, byte> clients = new ConcurrentDictionary<TcpClient, byte>();
    private Task listenTask;
    private int disposed;
    // Publish an immutable JSON snapshot so HTTP workers never read Unity objects.
    private volatile string state = "{\"visible\":false,\"count\":null}";
    private volatile FontAtlasSnapshot fontAtlas;
    private volatile string fontCaptureStatus = "Waiting for the timer font";
    private volatile bool stopped;

    public bool HasCustomFont => assets.Current.Font != null;

    public OverlayServer(string folder, int port = 17864)
    {
        this.port = port;
        // OBS runs locally. Loopback keeps the game state off the network.
        listener = new TcpListener(IPAddress.Loopback, port);
        assets = new OverlayAssets(string.IsNullOrEmpty(folder) ? AppContext.BaseDirectory : folder);
        SetState(false, 0, null, 3.7f, "", "");
    }

    public void Start()
    {
        listener.Start(16);
        listenTask = Task.Run(Listen);
    }

    public void SetState(bool visible, int todayCount, int? totalCount, float fontVh, string fontName,
        string displayText, string displayHeader = "")
    {
        var atlas = fontAtlas;
        var overlay = assets.Current;
        state = JsonSerializer.Serialize(new {
            visible, todayCount, totalCount, count = totalCount, fontVh, fontName, displayText, displayHeader,
            headerScale = CounterText.HeaderScale,
            customFont = overlay.Font != null, fontAtlasVersion = atlas?.Version,
            fontCaptureStatus = overlay.Font != null ? "Using custom font" : fontCaptureStatus,
            overlayRevision = overlay.Revision
        });
    }

    public void SetFontAtlas(FontAtlasSnapshot atlas) => fontAtlas = atlas;
    public void SetFontCaptureStatus(string status) => fontCaptureStatus = status;

    private async Task Listen()
    {
        while (!stopped)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                clients.TryAdd(client, 0);
                if (stopped)
                {
                    client.Dispose();
                    clients.TryRemove(client, out _);
                    return;
                }
                // Request parsing uses synchronous streams, so keep it off the accept loop.
                _ = Task.Run(() => HandleTracked(client));
            }
            catch (Exception) when (stopped) { return; }
            catch (SocketException) { await Task.Delay(250).ConfigureAwait(false); }
        }
    }

    private void HandleTracked(TcpClient client)
    {
        try { Handle(client); }
        finally { clients.TryRemove(client, out _); }
    }

    private void Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 2000;
                client.SendTimeout = 2000;
                using var stream = client.GetStream();
                // Bound header reads and timeouts for a small local HTTP endpoint.
                byte[] request = new byte[8192];
                int length = 0;
                while (length < request.Length)
                {
                    int read = stream.Read(request, length, request.Length - length);
                    if (read == 0) return;
                    length += read;
                    if (Encoding.ASCII.GetString(request, 0, length).Contains("\r\n\r\n")) break;
                }
                string headers = Encoding.ASCII.GetString(request, 0, length);
                string[] lines = headers.Split(new[] { "\r\n" }, StringSplitOptions.None);
                string[] first = lines[0].Split(' ');
                string host = "";
                foreach (string line in lines)
                    if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                        host = line.Substring(5).Trim();
                // Reject unexpected hosts to reduce exposure to DNS rebinding requests.
                if (first.Length < 2 ||
                    !(host.Equals("127.0.0.1:" + port, StringComparison.OrdinalIgnoreCase) ||
                      host.Equals("localhost:" + port, StringComparison.OrdinalIgnoreCase)))
                {
                    Reply(stream, 403, "Forbidden", "text/plain", Array.Empty<byte>());
                    return;
                }
                string path = first[1].Split('?')[0];
                if (first[0] == "OPTIONS" && (path == "/state" || path == "/font" || path.StartsWith("/font-atlas/", StringComparison.Ordinal)))
                {
                    Reply(stream, 204, "No Content", "text/plain", Array.Empty<byte>());
                    return;
                }
                if (first[0] != "GET")
                {
                    Reply(stream, 405, "Method Not Allowed", "text/plain", Array.Empty<byte>());
                    return;
                }
                var atlas = fontAtlas;
                var overlay = assets.Current;
                if (atlas != null && path == "/font-atlas/" + atlas.Version + ".png")
                    Reply(stream, 200, "OK", "image/png", atlas.Png);
                else if (atlas != null && path == "/font-atlas/" + atlas.Version + ".json")
                    Reply(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(atlas.Json));
                else if (path == "/state")
                    Reply(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(state));
                else if (path == "/overlay.js")
                    Reply(stream, 200, "OK", "text/javascript; charset=utf-8", overlay.Script);
                else if (path == "/overlay-refresh.js")
                    Reply(stream, 200, "OK", "text/javascript; charset=utf-8", overlay.RefreshScript);
                else if (path == "/overlay-revision")
                    Reply(stream, 200, "OK", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(overlay.Revision));
                else if (path == "/")
                    Reply(stream, 200, "OK", "text/html; charset=utf-8", overlay.Html);
                else if (path == "/font" && overlay.Font != null)
                    Reply(stream, 200, "OK", overlay.FontContentType, overlay.Font);
                else Reply(stream, 404, "Not Found", "text/plain", Array.Empty<byte>());
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (UnauthorizedAccessException) { }
            catch (ObjectDisposedException) when (stopped) { }
        }
    }

    private static void Reply(NetworkStream stream, int code, string reason, string type, byte[] body)
    {
        // OBS can load custom overlays from a local file, whose browser origin is "null".
        // State and assets can change during a session, so responses bypass the HTTP cache.
        string headers = "HTTP/1.1 " + code.ToString(CultureInfo.InvariantCulture) + " " + reason + "\r\n" +
            "Content-Type: " + type + "\r\n" +
            "Content-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n" +
            "Cache-Control: no-store\r\nConnection: close\r\n" +
            "Access-Control-Allow-Origin: null\r\n" +
            "Access-Control-Allow-Methods: GET, OPTIONS\r\n" +
            "Access-Control-Allow-Headers: *\r\n" +
            "Access-Control-Allow-Private-Network: true\r\n\r\n";
        byte[] head = Encoding.ASCII.GetBytes(headers);
        stream.Write(head, 0, head.Length);
        stream.Write(body, 0, body.Length);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stopped = true;
        try
        {
            listener.Stop();
            foreach (var client in clients.Keys) client.Dispose();
            if (listenTask != null && !listenTask.Wait(1000))
                throw new TimeoutException("Overlay listener did not stop in time.");
            // No new clients can be accepted after the listener has stopped.
            foreach (var client in clients.Keys) client.Dispose();
            if (!SpinWait.SpinUntil(() => clients.IsEmpty, 1000))
                throw new TimeoutException("Overlay request handlers did not stop in time.");
        }
        finally { assets.Dispose(); }
    }
}
