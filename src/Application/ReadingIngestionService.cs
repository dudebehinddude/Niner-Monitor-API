using NinerMonitor.Domain;
using NinerMonitor.Infrastructure.Persistence;

namespace NinerMonitor.Application;

/// <summary>
/// Validates, saves, and publishes readings from the collectors.
/// Readings that fail to save are not published.
/// </summary>
public sealed class ReadingIngestionService(
    ReadingsDatabase database,
    IReadOnlyList<Location> locations,
    IReadingPublisher publisher,
    ILogger<ReadingIngestionService> logger)
{
    public async Task IngestAsync(Reading reading, CancellationToken ct)
    {
        if (!Validate(reading))
        {
            logger.LogWarning("Rejected invalid {Kind} reading for {LocationId}.", reading.Kind, reading.LocationId);
            return;
        }

        try
        {
            await database.SaveAsync(reading, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Could not save {Kind} reading for {LocationId}.", reading.Kind, reading.LocationId);
            return; // only publish readings that were actually saved
        }

        await publisher.PublishAsync(reading);
    }

    private bool Validate(Reading reading) =>
        reading.IsValid() && locations.Any(location => location.Id == reading.LocationId && location.Supports(reading));
}
