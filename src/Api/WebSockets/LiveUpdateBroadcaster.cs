using System.Collections.Concurrent;
using NinerMonitor.Application;
using NinerMonitor.Domain;

namespace NinerMonitor.Api.WebSockets;

/// <summary>
/// Broadcasts saved readings to all open WebSockets subscribed to that location.
/// Drops any client that errors or takes over 5 seconds to receive a message.
/// </summary>
public sealed class LiveUpdateBroadcaster : IReadingPublisher
{
    private readonly ConcurrentDictionary<Guid, ClientConnection> _connections = new();

    public void Register(ClientConnection connection) => _connections[connection.Id] = connection;

    public void Remove(Guid connectionId) => _connections.TryRemove(connectionId, out _);

    public Task PublishAsync(Reading reading) => Task.WhenAll(
        _connections.Values
            .Where(connection => connection.WantsReading(reading))
            .Select(async connection =>
            {
                // Don't let one slow or dead client hold up everyone else.
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await connection.SendAsync(reading, timeout.Token);
                }
                catch
                {
                    Remove(connection.Id);
                }
            }));
}
