namespace NinerMonitor.Domain;

/// <summary>A tracked campus location, loaded from appsettings.json.</summary>
public sealed class Location
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>The location type: "parking", "library", or "dining".</summary>
    public required string Kind { get; init; }

    /// <summary>Returns whether this kind of location accepts the given reading.</summary>
    public bool Supports(Reading reading) => Kind switch
    {
        "parking" => reading is ParkingReading,
        "library" => reading is OccupancyReading or LibraryHoursReading,
        "dining" => reading is OccupancyReading,
        _ => false,
    };
}
