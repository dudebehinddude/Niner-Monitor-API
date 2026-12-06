using NinerMonitor.Domain;

namespace NinerMonitor.Api.WebSockets;

/// <summary>Represents one client's subscription to one location.</summary>
public sealed class Subscription(Location location)
{
    public Location Location => location;

    public bool Matches(Reading reading) => reading.LocationId == location.Id;
}
