using System.Text.Json.Serialization;

namespace NinerMonitor.Domain;

/// <summary>Number of people at a location. Used for both the library and the dining halls.</summary>
public sealed class OccupancyReading : Reading
{
    [JsonIgnore] // written as the "kind" field by the attributes on Reading
    public override string Kind => "occupancy";

    public int Occupancy { get; init; }
    public int? Capacity { get; init; }
    public bool? IsOpen { get; init; }

    public override bool IsValid() => base.IsValid() && Occupancy >= 0 && Capacity is null or > 0;
}
