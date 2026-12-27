using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace EuroNav.WindowsBridge;

internal static class Program
{
    private const int DefaultPort = 25555;
    private const int BroadcastHz = 20;

    public static async Task Main(string[] args)
    {
        bool demoMode = args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
        int port = DefaultPort;

        string tilesRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "tiles"));

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://+:{port}/");

        try
        {
            listener.Start();
        }
        catch (HttpListenerException)
        {
            Console.WriteLine("Notice: Run once as Administrator or bind localhost only if http://+ is restricted.");
            listener.Prefixes.Clear();
            listener.Prefixes.Add($"http://localhost:{port}/");
            listener.Start();
        }

        PrintBanner(port, demoMode, tilesRoot);

        var clients = new ConcurrentDictionary<Guid, WebSocket>();
        using var reader = new ScsSharedMemoryReader();
        TelemetryFrameDto? latestFrame = null;

        // Background telemetry polling & WebSocket broadcast loop (20 Hz)
        var broadcastTask = Task.Run(async () =>
        {
            var interval = TimeSpan.FromMilliseconds(1000.0 / BroadcastHz);
            while (!cts.IsCancellationRequested)
            {
                var frame = reader.ReadFrame(demoMode);
                if (frame is not null)
                {
                    latestFrame = frame;
                    var jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(frame));
                    var segment = new ArraySegment<byte>(jsonBytes);

                    foreach (var (id, socket) in clients)
                    {
                        if (socket.State != WebSocketState.Open)
                        {
                            clients.TryRemove(id, out _);
                            continue;
                        }
                        try
                        {
                            await socket.SendAsync(segment, WebSocketMessageType.Text, true, cts.Token);
                        }
                        catch
                        {
                            clients.TryRemove(id, out _);
                        }
                    }
                }
                await Task.Delay(interval, cts.Token);
            }
        }, cts.Token);

        // Accept WebSocket telemetry streams & concurrent HTTP requests (/tiles/* and JSON snapshot)
        while (!cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync();
            }
            catch
            {
                break;
            }

            if (ctx.Request.IsWebSocketRequest)
            {
                try
                {
                    var wsContext = await ctx.AcceptWebSocketAsync(null);
                    var id = Guid.NewGuid();
                    clients[id] = wsContext.WebSocket;
                    Console.WriteLine($"[+] Android client connected ({ctx.Request.RemoteEndPoint}) — Active: {clients.Count}");

                    _ = Task.Run(async () =>
                    {
                        var rxBuf = new byte[512];
                        try
                        {
                            while (wsContext.WebSocket.State == WebSocketState.Open && !cts.IsCancellationRequested)
                            {
                                var res = await wsContext.WebSocket.ReceiveAsync(rxBuf, cts.Token);
                                if (res.MessageType == WebSocketMessageType.Close) break;
                            }
                        }
                        catch
                        {
                            // Client dropped connection
                        }
                        finally
                        {
                            clients.TryRemove(id, out _);
                            Console.WriteLine($"[-] Client disconnected — Active: {clients.Count}");
                        }
                    });
                }
                catch
                {
                    SafeClose(ctx.Response);
                }
            }
            else
            {
                var frameSnapshot = latestFrame;
                _ = Task.Run(() => HandleHttpRequestAsync(ctx, tilesRoot, frameSnapshot, cts.Token));
            }
        }

        await broadcastTask;
    }

    private static async Task HandleHttpRequestAsync(
        HttpListenerContext ctx,
        string tilesRoot,
        TelemetryFrameDto? latestFrame,
        CancellationToken ct)
    {
        var req = ctx.Request;
        var res = ctx.Response;

        try
        {
            res.Headers["Access-Control-Allow-Origin"] = "*";
            res.Headers["Access-Control-Allow-Methods"] = "GET, HEAD, OPTIONS";
            res.Headers["Access-Control-Allow-Headers"] = "Content-Type, Accept";

            if (string.Equals(req.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                res.StatusCode = 204;
                res.ContentLength64 = 0;
                SafeClose(res);
                return;
            }

            string rawPath = req.Url?.AbsolutePath ?? "/";

            // Serve local offline ts-map files from <ExeDir>/tiles on /tiles/{*path}
            if (rawPath.StartsWith("/tiles/", StringComparison.OrdinalIgnoreCase))
            {
                await ServeLocalTileFileAsync(req, res, tilesRoot, rawPath.Substring("/tiles/".Length), ct);
                return;
            }

            // Default HTTP telemetry JSON snapshot endpoint
            res.StatusCode = 200;
            res.ContentType = "application/json; charset=utf-8";
            var payload = latestFrame is not null
                ? JsonSerializer.Serialize(latestFrame)
                : "{\"status\":\"waiting_for_ets2\"}";
            var bytes = Encoding.UTF8.GetBytes(payload);
            res.ContentLength64 = bytes.Length;
            if (!string.Equals(req.HttpMethod, "HEAD", StringComparison.OrdinalIgnoreCase))
            {
                await res.OutputStream.WriteAsync(bytes, ct);
            }
            SafeClose(res);
        }
        catch
        {
            SafeClose(res);
        }
    }

    private static async Task ServeLocalTileFileAsync(
        HttpListenerRequest req,
        HttpListenerResponse res,
        string tilesRoot,
        string relativeUrlPath,
        CancellationToken ct)
    {
        string decoded = Uri.UnescapeDataString(relativeUrlPath).TrimStart('/', '\\');
        if (string.IsNullOrWhiteSpace(decoded) || !Directory.Exists(tilesRoot))
        {
            res.StatusCode = 404;
            res.ContentLength64 = 0;
            SafeClose(res);
            return;
        }

        string? resolvedPath = ResolveSafePath(tilesRoot, decoded);

        // Seamless fallback: if /tiles/Tiles/{z}/{x}/{y}.png is requested but tiles are placed directly at /tiles/{z}/{x}/{y}.png
        if ((resolvedPath is null || !File.Exists(resolvedPath)) &&
            decoded.StartsWith("Tiles/", StringComparison.OrdinalIgnoreCase))
        {
            string fallbackRel = decoded.Substring("Tiles/".Length);
            string? fallbackPath = ResolveSafePath(tilesRoot, fallbackRel);
            if (fallbackPath is not null && File.Exists(fallbackPath))
            {
                resolvedPath = fallbackPath;
            }
        }

        if (resolvedPath is null || !File.Exists(resolvedPath))
        {
            // Clean 404 for empty ocean / outside-map tiles or missing JSON files without crashing
            res.StatusCode = 404;
            res.ContentLength64 = 0;
            SafeClose(res);
            return;
        }

        string ext = Path.GetExtension(resolvedPath).ToLowerInvariant();
        res.ContentType = ext switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".json" => "application/json; charset=utf-8",
            _ => "application/octet-stream"
        };

        res.Headers["Cache-Control"] = ext == ".json"
            ? "public, max-age=300"
            : "public, max-age=86400";
        res.StatusCode = 200;

        byte[] fileBytes = await File.ReadAllBytesAsync(resolvedPath, ct);
        res.ContentLength64 = fileBytes.Length;

        if (!string.Equals(req.HttpMethod, "HEAD", StringComparison.OrdinalIgnoreCase))
        {
            await res.OutputStream.WriteAsync(fileBytes, ct);
        }

        SafeClose(res);
    }

    private static string? ResolveSafePath(string rootDir, string relativePath)
    {
        try
        {
            string normalizedRel = relativePath.Replace('/', Path.DirectorySeparatorChar);
            string fullRoot = Path.GetFullPath(rootDir);
            if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
            {
                fullRoot += Path.DirectorySeparatorChar;
            }
            string candidate = Path.GetFullPath(Path.Combine(fullRoot, normalizedRel));
            return candidate.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)
                ? candidate
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static void SafeClose(HttpListenerResponse res)
    {
        try
        {
            res.Close();
        }
        catch
        {
            // Ignore errors if client already disconnected
        }
    }

    private static void PrintBanner(int port, bool demoMode, string tilesRoot)
    {
        bool hasTiles = Directory.Exists(tilesRoot);
        Console.WriteLine("============================================================");
        Console.WriteLine("  EuroNav Windows Telemetry Bridge (.NET 8)");
        Console.WriteLine($"  Mode: {(demoMode ? "DEMO STREAM" : "LIVE ETS2 (Local\\SCSTelemetry)")}");
        Console.WriteLine($"  Local Tiles Dir: {tilesRoot} [{(hasTiles ? "READY" : "NOT FOUND - create tiles/ folder")}]");
        Console.WriteLine("============================================================");
        foreach (var ip in GetLanIps())
        {
            Console.WriteLine($"  Android WebSocket URL: ws://{ip}:{port}/telemetry");
            Console.WriteLine($"  Local Map Tiles URL:   http://{ip}:{port}/tiles/");
        }
        Console.WriteLine("  Press Ctrl+C to stop.");
        Console.WriteLine();
    }

    private static IEnumerable<string> GetLanIps()
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            foreach (var addr in ni.GetIPProperties().UnicastAddresses)
            {
                if (addr.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(addr.Address))
                {
                    yield return addr.Address.ToString();
                }
            }
        }
    }
}
