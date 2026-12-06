using System.Text.Json.Serialization;

namespace NinerMonitor.Domain;

/// <summary>Availability of one parking deck.</summary>
public sealed class ParkingReading : Reading
{
    [JsonIgnore] // written as the "kind" field by the attributes on Reading
    public override string Kind => "parking";

    /// <summary>Fraction of the deck that is open, from 0.0 (full) to 1.0 (empty).</summary>
    public double PercentAvailable { get; init; }

    public override bool IsValid() => base.IsValid() && PercentAvailable is >= 0 and <= 1;
}
