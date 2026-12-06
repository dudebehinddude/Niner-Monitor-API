using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using NinerMonitor.Domain;

namespace NinerMonitor.Api.WebSockets;

/// <summary>Wraps one connected WebSocket client and the locations it subscribes to.</summary>
public sealed class ClientConnection(WebSocket socket)
{
    /// <summary>
    /// Serializes sends.
    /// A WebSocket allows only one send at a time, and live updates can overlap with replies.
    /// </summary>
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly ConcurrentDictionary<string, Subscription> _subscriptions = new();

    public Guid Id { get; } = Guid.NewGuid();

    public void Subscribe(Location location) => _subscriptions.TryAdd(location.Id, new Subscription(location));

    public void Unsubscribe(string locationId) => _subscriptions.TryRemove(locationId, out _);

    public bool WantsReading(Reading reading) => _subscriptions.Values.Any(subscription => subscription.Matches(reading));

    public Task SendAsync(Reading reading, CancellationToken ct) => SendJsonAsync(new { type = "reading", reading }, ct);

    public async Task SendJsonAsync(object message, CancellationToken ct)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);
        await _sendLock.WaitAsync(ct);
        try
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    /// <summary>Returns the next text message, or null once the client disconnects.</summary>
    public async Task<string?> ReceiveAsync(CancellationToken ct)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        return Encoding.UTF8.GetString(message.ToArray());
    }
}
