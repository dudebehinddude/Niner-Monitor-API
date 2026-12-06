using System.Text.Json;
using Microsoft.Extensions.Logging;
using NinerMonitor.Application;
using NinerMonitor.Domain;

namespace NinerMonitor.Infrastructure.Collectors;

/// <summary>
/// Collects parking deck availability.
/// Reads the parking site's server-sent event stream, which pushes a new "data:" line whenever availability changes.
/// </summary>
public sealed class ParkingCollector(ReadingIngestionService ingestion, ILogger<ParkingCollector> logger)
    : SourceCollector(ingestion, logger)
{
    private const string StreamUri = "https://parkingavailability.charlotte.edu/decks/stream";
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(10);

    /// <summary>Maps lot codes from the parking feed to location ids.</summary>
    private static readonly Dictionary<string, string> DeckIds = new()
    {
        ["CD FS"] = "cone-deck-fs",
        ["CD VS"] = "cone-deck-vs",
        ["CRI"] = "cri-deck",
        ["ED1"] = "east-deck-1",
        ["ED2/3"] = "east-deck-2-3",
        ["NORTH"] = "north-deck",
        ["SOUTH"] = "south-village-deck",
        ["UDL"] = "union-deck-lower",
        ["UDU"] = "union-deck-upper",
        ["WEST"] = "west-deck",
    };

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };

    private sealed record Deck(string LotCode, double? PercentAvailable);

    protected override async Task CollectAsync(CancellationToken ct)
    {
        using var response = await _http.GetAsync(StreamUri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        using var stream = new StreamReader(await response.Content.ReadAsStreamAsync(ct));

        while (true)
        {
            // If the stream goes quiet for too long, give up so the base class reconnects.
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(IdleTimeout);
            var line = await stream.ReadLineAsync(idle.Token);
            if (line is null)
            {
                return; // server closed the stream
            }

            if (!line.StartsWith("data:"))
            {
                continue;
            }

            var decks = JsonSerializer.Deserialize<Deck[]>(line["data:".Length..], JsonSerializerOptions.Web) ?? [];
            foreach (var deck in decks)
            {
                if (DeckIds.TryGetValue(deck.LotCode, out var locationId) && deck.PercentAvailable is { } percent)
                {
                    await IngestAsync(new ParkingReading
                    {
                        LocationId = locationId,
                        Source = "charlotte-parking",
                        PercentAvailable = percent,
                    }, ct);
                }
            }
        }
    }
}
