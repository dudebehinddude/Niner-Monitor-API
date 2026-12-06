using System.Text.Json.Serialization;

namespace NinerMonitor.Domain;

/// <summary>
/// Base class for a single measurement taken at one location.
/// The JSON attributes add a "kind" field so a stored reading can be read back as the right subclass.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ParkingReading), "parking")]
[JsonDerivedType(typeof(OccupancyReading), "occupancy")]
[JsonDerivedType(typeof(LibraryHoursReading), "library_hours")]
public abstract class Reading
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string LocationId { get; init; }
    public required string Source { get; init; }
    public DateTime CollectedAt { get; init; } = DateTime.UtcNow;

    public abstract string Kind { get; }

    public virtual bool IsValid() => CollectedAt.Kind == DateTimeKind.Utc;
}
