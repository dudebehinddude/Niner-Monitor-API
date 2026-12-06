using System.Text.Json.Serialization;

namespace NinerMonitor.Domain;

/// <summary>Atkins Library's opening hours for one day, in UTC.</summary>
public sealed class LibraryHoursReading : Reading
{
    [JsonIgnore] // written as the "kind" field by the attributes on Reading
    public override string Kind => "library_hours";

    public DateOnly ServiceDate { get; init; }
    public DateTime? OpensAt { get; init; }
    public DateTime? ClosesAt { get; init; }
    public bool IsClosed { get; init; }

    public override bool IsValid() =>
        base.IsValid() && (IsClosed ? OpensAt is null && ClosesAt is null : ClosesAt > OpensAt);
}
