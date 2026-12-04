using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var webRoot = app.Configuration["WebBuild"];

if (!string.IsNullOrWhiteSpace(webRoot))
{
    var files = new PhysicalFileProvider(Path.GetFullPath(webRoot));
    var types = new FileExtensionContentTypeProvider();
    types.Mappings[".data"] = "application/octet-stream";
    types.Mappings[".wasm"] = "application/wasm";
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files, ContentTypeProvider = types });
}

app.UseWebSockets();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/ws", ProbeSocket.RunAsync);
app.Run();

static class ProbeSocket
{
    private const int MaxMessageBytes = 4096;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task RunAsync(HttpContext context, ILoggerFactory loggerFactory)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (context.Request.Headers.TryGetValue("Origin", out var origins)
            && (origins.Count != 1 || !IsSameOrigin(context.Request, origins[0])))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        try
        {
            await ExchangeAsync(socket, context.RequestAborted);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
        }
        catch (WebSocketException exception)
        {
            loggerFactory.CreateLogger("ProbeSocket").LogDebug(exception, "WebSocket disconnected");
        }
    }

    private static bool IsSameOrigin(HttpRequest request, string? origin)
    {
        return Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            && string.Equals(uri.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task ExchangeAsync(WebSocket socket, CancellationToken cancellation)
    {
        var buffer = new byte[MaxMessageBytes];
        var received = 0;
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(received), cancellation);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancellation);
                return;
            }

            if (result.MessageType != WebSocketMessageType.Text)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.InvalidMessageType, null, cancellation);
                return;
            }

            received += result.Count;
            if (!result.EndOfMessage)
            {
                if (received < buffer.Length)
                    continue;

                await socket.CloseOutputAsync(WebSocketCloseStatus.MessageTooBig, null, cancellation);
                return;
            }

            var reply = Reply(buffer.AsSpan(0, received));
            await socket.SendAsync(reply.AsMemory(), WebSocketMessageType.Text, true, cancellation);
            received = 0;
        }
    }

    private static byte[] Reply(ReadOnlySpan<byte> message)
    {
        try
        {
            var ping = JsonSerializer.Deserialize<Ping>(message, Json);
            if (ping is { Type: "ping", RequestId.Length: > 0 and <= 64 })
            {
                return JsonSerializer.SerializeToUtf8Bytes(
                    new { type = "pong", ping.RequestId, serverTime = DateTimeOffset.UtcNow.ToString("O") }, Json);
            }
        }
        catch (JsonException)
        {
        }

        return JsonSerializer.SerializeToUtf8Bytes(new { type = "error", message = "Expected a ping with a requestId" }, Json);
    }

    private sealed record Ping(string Type, string RequestId);
}
