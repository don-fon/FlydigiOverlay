using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace FlydigiOverlay.App;

internal sealed class Overlay : IDisposable
{
    private readonly RawInput input = new();
    private readonly Lock gate = new();
    private readonly List<FrameBuffer> clients = [];
    private readonly CancellationTokenSource stop = new();
    private readonly Task publisher;
    private Pad current;
    private volatile byte[] layout = [];
    private WebApplication? server;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public string? InputError => input.Error;
    public Pad Current { get { lock (gate) return current; } }
    public int Clients { get { lock (gate) return clients.Count; } }
    public string Address { get; private set; } = "";

    public Overlay() => publisher = Task.Run(Publish);
    public byte[] Update(Settings settings, Profile? profile)
    {
        var keys = Enum.GetValues<KeyId>().Where(k => k != KeyId.Home).ToDictionary(k => k.ToString(),
            k => new { bit = (int)k, label = settings.Resolve(k, profile?.Targets.GetValueOrDefault(k)) });
        return layout = JsonSerializer.SerializeToUtf8Bytes(new {
            keys, settings.Logo, settings.Chevron, settings.Color,
            settings.BackgroundColor, settings.BackgroundTransparency
        }, Json);
    }

    private async Task Publish()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16));
        while (await timer.WaitForNextTickAsync(stop.Token))
        {
            var pad = input.Sample();
            lock (gate)
            {
                current = pad;
                foreach (var client in clients) client.Push(pad, Environment.TickCount64);
            }
        }
    }

    internal static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(Overlay).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }

    public async Task Listen(int port)
    {
        var origin = $"http://127.0.0.1:{port}";
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, port));
        var app = builder.Build();
        var html = Resource("overlay.html").Replace("<!--pad-->", Resource("pad.svg"));
        var script = Resource("overlay.js");
        app.UseWebSockets();
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            if (ctx.Request.Host.Value != $"127.0.0.1:{port}") { ctx.Response.StatusCode = 403; return; }
            await next();
        });
        app.MapGet("/overlay", () => Results.Content(html, "text/html; charset=utf-8"));
        app.MapGet("/overlay.js", () => Results.Content(script, "text/javascript; charset=utf-8"));
        app.MapGet("/state", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest || ctx.Request.Headers.Origin != origin)
            { ctx.Response.StatusCode = 403; return; }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, ctx.RequestAborted);
            var buffer = new FrameBuffer();
            lock (gate) { buffer.Push(current, Environment.TickCount64); clients.Add(buffer); }
            try
            {
                var send = StreamFrames(ws, buffer, cancel.Token);
                var receive = ws.ReceiveAsync(new ArraySegment<byte>(new byte[128]), cancel.Token);
                await Task.WhenAny(send, receive);
                cancel.Cancel();
                await Task.WhenAll(send, receive);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException) { }
            finally { lock (gate) clients.Remove(buffer); }
        });
        try { await app.StartAsync(stop.Token); }
        catch { await app.DisposeAsync(); throw; }
        var previous = server;
        server = app;
        Address = origin + "/overlay";
        if (previous != null)
        {
            using var timeout = new CancellationTokenSource(500);
            await previous.StopAsync(timeout.Token);
            await previous.DisposeAsync();
        }
    }

    private async Task StreamFrames(WebSocket socket, FrameBuffer client, CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16));
        byte[]? sent = null;
        Pad? last = null;
        long next = 0, seq = 0;
        do
        {
            var snapshot = layout;
            if (sent != snapshot)
            {
                await socket.SendAsync(snapshot.AsMemory(), WebSocketMessageType.Text, true, token);
                sent = snapshot;
            }
            long now = Environment.TickCount64;
            Pad pad;
            lock (gate) pad = client.Take(now);
            if (pad == last && now < next) continue;
            var payload = JsonSerializer.SerializeToUtf8Bytes(new { seq = ++seq, pad }, Json);
            await socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Text, true, token);
            last = pad;
            next = now + 1000;
        } while (await timer.WaitForNextTickAsync(token));
    }

    public void Dispose()
    {
        stop.Cancel();
        input.Dispose();
        try { publisher.GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
        if (server != null) Task.Run(async () => await server.DisposeAsync()).Wait(2500);
        stop.Dispose();
    }
}
