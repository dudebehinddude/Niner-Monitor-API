using NinerMonitor.Domain;

namespace NinerMonitor.Application;

/// <summary>
/// Sends saved readings to live subscribers.
/// Lets ingestion publish updates without referencing the WebSocket code.
/// </summary>
public interface IReadingPublisher
{
    Task PublishAsync(Reading reading);
}
