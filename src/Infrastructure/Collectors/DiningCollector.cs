using System.Text.Json;
using Microsoft.Extensions.Logging;
using NinerMonitor.Application;
using NinerMonitor.Domain;
using SocketIO.Core;
using SocketIOClient;

namespace NinerMonitor.Infrastructure.Collectors;

/// <summary>
/// Collects SoVi and Social 704 occupancy from SafeSpace over Socket.IO.
/// Opens one connection per dining hall because occupancy events don't say which hall they belong to.
/// </summary>
public sealed class DiningCollector(ReadingIngestionService ingestion, ILogger<DiningCollector> logger)
    : SourceCollector(ingestion, logger)
{
    /// <summary>Maps location ids to SafeSpace space ids.</summary>
    private static readonly Dictionary<string, string> SpaceIds = new()
    {
        ["sovi"] = "15da3cfa-044a-4ef7-92d9-f77f54c9fc3b",
        ["social-704"] = "7a9c0a24-920c-42c7-872d-74f1e98bcf01",
    };

    protected override async Task CollectAsync(CancellationToken ct)
    {
        var clients = SpaceIds.Select(space => Connect(space.Key, space.Value, ct)).ToList();
        try
        {
            await Task.WhenAll(clients.Select(client => client.ConnectAsync()));
            // The library reconnects on its own, so just wait until the app stops.
            await Task.Delay(Timeout.Infinite, ct);
        }
        finally
        {
            clients.ForEach(client => client.Dispose());
        }
    }

    private SocketIOClient.SocketIO Connect(string locationId, string spaceId, CancellationToken ct)
    {
        var client = new SocketIOClient.SocketIO("https://app.safespace.io/", new SocketIOOptions
        {
            Path = "/veart/socket.io",
            EIO = EngineIO.V3,
        });
        int? capacity = null;

        // Library callbacks run outside our code, so catch errors here instead of crashing the app.
        void On(string eventName, Func<JsonElement, Task> handle) => client.On(eventName, async response =>
        {
            try
            {
                await handle(response.GetValue<JsonElement>());
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Logger.LogError(ex, "Bad {Event} message for {LocationId}.", eventName, locationId);
            }
        });

        // Ask for this space's updates each time we (re)connect.
        client.OnConnected += async (_, _) =>
        {
            try
            {
                await client.EmitAsync("manualoccupancy:subscribe", spaceId);
                await client.EmitAsync("manualoccupancy:spaceupdate-subscribe", spaceId);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Could not subscribe to {LocationId}.", locationId);
            }
        };

        // {"space": {"maxCapacity": 500, ...}}
        On("manualoccupancy:spaceupdate", json =>
        {
            capacity = json.GetProperty("space").GetProperty("maxCapacity").GetInt32();
            return Task.CompletedTask;
        });

        // {"occupants": 123, ...}
        On("manualoccupancy:data", json => IngestAsync(new OccupancyReading
        {
            LocationId = locationId,
            Source = "safespace-dining",
            Occupancy = json.GetProperty("occupants").GetInt32(),
            Capacity = capacity,
        }, ct));

        return client;
    }
}
