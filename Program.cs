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

        PrintBanner(port, demoMode);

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

        // Accept WebSocket & HTTP snapshot connections from Android over LAN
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
                    finally
                    {
                        clients.TryRemove(id, out _);
                        Console.WriteLine($"[-] Client disconnected — Active: {clients.Count}");
                    }
                });
            }
            else
            {
                ctx.Response.AddHeader("Access-Control-Allow-Origin", "*");
                ctx.Response.ContentType = "application/json";
                var payload = latestFrame is not null
                    ? JsonSerializer.Serialize(latestFrame)
                    : "{\"status\":\"waiting_for_ets2\"}";
                var bytes = Encoding.UTF8.GetBytes(payload);
                await ctx.Response.OutputStream.WriteAsync(bytes, cts.Token);
                ctx.Response.Close();
            }
        }

        await broadcastTask;
    }

    private static void PrintBanner(int port, bool demoMode)
    {
        Console.WriteLine("============================================================");
        Console.WriteLine("  EuroNav Windows Telemetry Bridge (.NET 8)");
        Console.WriteLine($"  Mode: {(demoMode ? "DEMO STREAM" : "LIVE ETS2 (Local\\SCSTelemetry)")}");
        Console.WriteLine("============================================================");
        foreach (var ip in GetLanIps())
        {
            Console.WriteLine($"  Android WebSocket URL: ws://{ip}:{port}/telemetry");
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
