using System.Net.WebSockets;
using System.Text.Json;
using NinerMonitor.Application;

namespace NinerMonitor.Api.WebSockets;

/// <summary>
/// Handles WebSocket connections at /ws/readings. Clients send messages like
/// {"action": "subscribe", "locations": ["sovi"]} and receive a snapshot of current readings,
/// followed by each new reading.
/// </summary>
public sealed class WebSocketEndpoint(ReadingQueryService queries, LiveUpdateBroadcaster broadcaster)
{
    private sealed record ClientMessage(string? Action, string[]? Locations);

    public async Task HandleAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var connection = new ClientConnection(socket);
        var ct = context.RequestAborted;
        broadcaster.Register(connection);
        try
        {
            while (await connection.ReceiveAsync(ct) is { } text)
            {
                await HandleMessageAsync(connection, text, ct);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            // Client went away without closing cleanly. Nothing to do.
        }
        finally
        {
            broadcaster.Remove(connection.Id);
        }
    }

    private async Task HandleMessageAsync(ClientConnection connection, string text, CancellationToken ct)
    {
        try
        {
            var message = ValidateMessage(text);
            if (message.Action == "subscribe")
            {
                // Send what we have now, then start sending new readings.
                var current = await queries.GetCurrentAsync(message.Locations!, ct);
                await connection.SendJsonAsync(new { type = "snapshot", readings = current }, ct);
                foreach (var location in queries.Locations.Where(l => message.Locations!.Contains(l.Id)))
                {
                    connection.Subscribe(location);
                }
            }
            else
            {
                foreach (var id in message.Locations!)
                {
                    connection.Unsubscribe(id);
                }

                await connection.SendJsonAsync(new { type = "unsubscribed", locations = message.Locations }, ct);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or JsonException)
        {
            await connection.SendJsonAsync(new { type = "error", error = ex.Message }, ct);
        }
    }

    private ClientMessage ValidateMessage(string text)
    {
        var message = JsonSerializer.Deserialize<ClientMessage>(text, JsonSerializerOptions.Web);
        if (message?.Action is not ("subscribe" or "unsubscribe") || message.Locations is not { Length: > 0 })
        {
            throw new ArgumentException("Send {\"action\": \"subscribe\" or \"unsubscribe\", \"locations\": [...]}.");
        }

        var unknown = message.Locations.Where(id => !queries.LocationExists(id)).ToArray();
        if (unknown.Length > 0)
        {
            throw new ArgumentException($"Unknown location(s): {string.Join(", ", unknown)}");
        }

        return message;
    }
}
