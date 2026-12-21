using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RestartCounter;

internal sealed class OverlayServer : IDisposable
{
    private readonly int port;
    private readonly string folder;
    private readonly string fontPath;
    private readonly byte[] defaultHtml;
    private readonly TcpListener listener;
    // Publish an immutable JSON snapshot so HTTP workers never read Unity objects.
    private volatile string state = "{\"visible\":false,\"count\":null}";
    private volatile bool stopped;

    public OverlayServer(string folder, int port = 17864)
    {
        this.port = port;
        // OBS runs locally. Loopback keeps the game state off the network.
        listener = new TcpListener(IPAddress.Loopback, port);
        this.folder = string.IsNullOrEmpty(folder) ? AppContext.BaseDirectory : folder;
        foreach (string extension in new[] { "woff2", "ttf", "otf" })
        {
            string candidate = Path.Combine(this.folder, "overlay-font." + extension);
            if (File.Exists(candidate)) { fontPath = candidate; break; }
        }
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("RestartCounter.overlay.html");
        if (resource == null) throw new InvalidOperationException("Embedded overlay missing.");
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        defaultHtml = buffer.ToArray();
    }

    public void Start()
    {
        listener.Start(16);
        _ = Task.Run(Listen);
    }

    public void SetState(bool visible, int todayCount, int? totalCount, float fontVh, string fontName)
    {
        state = JsonSerializer.Serialize(new {
            visible, todayCount, totalCount, count = totalCount, fontVh, fontName, customFont = fontPath != null
        });
    }

    private async Task Listen()
    {
        while (!stopped)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                _ = Task.Run(() => Handle(client));
            }
            catch (Exception) when (stopped) { return; }
            catch (SocketException) { await Task.Delay(250).ConfigureAwait(false); }
        }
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
                if (first[0] == "OPTIONS" && (path == "/state" || path == "/font"))
                {
                    Reply(stream, 204, "No Content", "text/plain", Array.Empty<byte>());
                    return;
                }
                if (first[0] != "GET")
                {
                    Reply(stream, 405, "Method Not Allowed", "text/plain", Array.Empty<byte>());
                    return;
                }
                if (path == "/state")
                    Reply(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(state));
                else if (path == "/")
                {
                    string custom = Path.Combine(folder, "overlay.html");
                    Reply(stream, 200, "OK", "text/html; charset=utf-8",
                        File.Exists(custom) ? File.ReadAllBytes(custom) : defaultHtml);
                }
                else if (path == "/font" && fontPath != null && File.Exists(fontPath))
                {
                    string extension = Path.GetExtension(fontPath).ToLowerInvariant();
                    string mime = extension == ".woff2" ? "font/woff2" :
                                  extension == ".otf" ? "font/otf" : "font/ttf";
                    Reply(stream, 200, "OK", mime, File.ReadAllBytes(fontPath));
                }
                else Reply(stream, 404, "Not Found", "text/plain", Array.Empty<byte>());
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Reply(NetworkStream stream, int code, string reason, string type, byte[] body)
    {
        // OBS can load custom overlays from a local file, whose browser origin is "null".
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
        stopped = true;
        listener.Stop();
    }
}
