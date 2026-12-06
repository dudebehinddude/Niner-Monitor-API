using System.Text.Json;
using Microsoft.Extensions.Logging;
using NinerMonitor.Application;
using NinerMonitor.Domain;

namespace NinerMonitor.Infrastructure.Collectors;

/// <summary>Collects Atkins Library occupancy every minute and opening hours every 15 minutes.</summary>
public sealed class LibraryCollector(ReadingIngestionService ingestion, ILogger<LibraryCollector> logger)
    : SourceCollector(ingestion, logger)
{
    private const string OccupancyUri = "https://atkinsapi.charlotte.edu/occupancy/get/";
    private const string HoursUri = "https://atkinsapi.charlotte.edu/hours/";
    private const string LocationId = "atkins-library";
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan HoursPollInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeZoneInfo CampusTime = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private readonly HttpClient _http = new();

    protected override async Task CollectAsync(CancellationToken ct)
    {
        var lastHoursPoll = DateTime.MinValue;
        while (true)
        {
            await IngestAsync(await GetOccupancyAsync(ct), ct);

            if (DateTime.UtcNow - lastHoursPoll >= HoursPollInterval)
            {
                await IngestAsync(await GetHoursAsync(ct), ct);
                lastHoursPoll = DateTime.UtcNow;
            }

            await Task.Delay(PollInterval, ct);
        }
    }

    /// <summary>
    /// Fetches current library occupancy.
    /// The API returns a number while the library is open and a string like "CLØSED" otherwise.
    /// </summary>
    private async Task<OccupancyReading> GetOccupancyAsync(CancellationToken ct)
    {
        using var json = JsonDocument.Parse(await _http.GetStringAsync(OccupancyUri, ct));
        var value = json.RootElement.GetProperty("atkins_current_occupancy");
        var text = value.ValueKind == JsonValueKind.Number ? value.GetRawText() : value.GetString();
        var isOpen = int.TryParse(text, out var occupancy);

        return new OccupancyReading
        {
            LocationId = LocationId,
            Source = "atkins-occupancy",
            Occupancy = isOpen ? occupancy : 0,
            IsOpen = isOpen,
        };
    }

    /// <summary>
    /// Fetches today's library hours and converts them to UTC.
    /// Uses building "1" in the response, which is the main library.
    /// </summary>
    private async Task<LibraryHoursReading> GetHoursAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, CampusTime));
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["view"] = "all",
            ["date"] = today.ToString("yyyy-MM-dd"),
        });
        using var response = await _http.PostAsync(HoursUri, form, ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));

        var entry = json.RootElement.GetProperty("data").GetProperty("1").GetProperty("data")
            .EnumerateArray()
            .FirstOrDefault(e => e.GetProperty("date").GetString() == today.ToString("yyyy-MM-dd"));

        var closed = entry.ValueKind == JsonValueKind.Undefined
            || (entry.TryGetProperty("isClosed", out var isClosed) && isClosed.ToString() is "1" or "true" or "True");

        if (closed)
        {
            return new LibraryHoursReading { LocationId = LocationId, Source = "atkins-hours", ServiceDate = today, IsClosed = true };
        }

        var open = TimeOnly.Parse(entry.GetProperty("open").GetString()!);
        var close = TimeOnly.Parse(entry.GetProperty("close").GetString()!);
        var closeDate = close <= open ? today.AddDays(1) : today; // e.g. open 7am, close 2am the next day

        return new LibraryHoursReading
        {
            LocationId = LocationId,
            Source = "atkins-hours",
            ServiceDate = today,
            OpensAt = TimeZoneInfo.ConvertTimeToUtc(today.ToDateTime(open), CampusTime),
            ClosesAt = TimeZoneInfo.ConvertTimeToUtc(closeDate.ToDateTime(close), CampusTime),
        };
    }
}
