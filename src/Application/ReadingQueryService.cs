using NinerMonitor.Domain;
using NinerMonitor.Infrastructure.Persistence;

namespace NinerMonitor.Application;

/// <summary>
/// Answers current and historical reading queries for REST and WebSocket clients.
/// Throws <see cref="ArgumentException"/> for unknown locations or an invalid time range.
/// </summary>
public sealed class ReadingQueryService(ReadingsDatabase database, IReadOnlyList<Location> locations)
{
    public IReadOnlyList<Location> Locations => locations;

    public bool LocationExists(string id) => locations.Any(location => location.Id == id);

    /// <summary>
    /// Returns the newest readings for the given locations, or for every location if none are given.
    /// </summary>
    public Task<List<Reading>> GetCurrentAsync(string[] locationIds, CancellationToken ct)
    {
        if (locationIds.Length == 0)
        {
            locationIds = locations.Select(location => location.Id).ToArray();
        }

        var unknown = locationIds.Where(id => !LocationExists(id)).ToArray();
        if (unknown.Length > 0)
        {
            throw new ArgumentException($"Unknown location(s): {string.Join(", ", unknown)}");
        }

        return database.GetCurrentAsync(locationIds, ct);
    }

    public Task<List<Reading>> GetHistoryAsync(string locationId, DateTime from, DateTime to, CancellationToken ct)
    {
        if (!LocationExists(locationId))
        {
            throw new ArgumentException($"Unknown location: {locationId}");
        }

        if (from > to)
        {
            throw new ArgumentException("'from' must be before 'to'.");
        }

        return database.GetHistoryAsync(locationId, from, to, ct);
    }
}
