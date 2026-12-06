using System.Text.Json;
using System.Text.Json.Nodes;
using NinerMonitor.Domain;
using Npgsql;
using NpgsqlTypes;

namespace NinerMonitor.Infrastructure.Persistence;

/// <summary>
/// Stores and queries readings in PostgreSQL.
/// Every reading kind shares one table, with kind-specific fields in the JSONB "data" column.
/// </summary>
public sealed class ReadingsDatabase(NpgsqlDataSource db)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        AllowOutOfOrderMetadataProperties = true,
    };

    /// <summary>Fields stored in their own columns, and therefore left out of "data".</summary>
    private static readonly string[] ColumnFields = ["kind", "id", "locationId", "source", "collectedAt"];

    public async Task CreateTableAsync()
    {
        await using var cmd = db.CreateCommand("""
            CREATE TABLE IF NOT EXISTS readings (
                id UUID PRIMARY KEY,
                location_id TEXT NOT NULL,
                source TEXT NOT NULL,
                kind TEXT NOT NULL,
                collected_at TIMESTAMPTZ NOT NULL,
                data JSONB NOT NULL
            );
            CREATE INDEX IF NOT EXISTS readings_location_time ON readings (location_id, collected_at);
            """);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task SaveAsync(Reading reading, CancellationToken ct)
    {
        var data = JsonSerializer.SerializeToNode(reading, Json)!.AsObject();
        foreach (var field in ColumnFields)
        {
            data.Remove(field);
        }

        await using var cmd = db.CreateCommand(
            "INSERT INTO readings (id, location_id, source, kind, collected_at, data) VALUES ($1, $2, $3, $4, $5, $6)");
        cmd.Parameters.AddWithValue(reading.Id);
        cmd.Parameters.AddWithValue(reading.LocationId);
        cmd.Parameters.AddWithValue(reading.Source);
        cmd.Parameters.AddWithValue(reading.Kind);
        cmd.Parameters.AddWithValue(reading.CollectedAt);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb, data.ToJsonString());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Returns the newest reading of each kind for each of the given locations.</summary>
    public Task<List<Reading>> GetCurrentAsync(string[] locationIds, CancellationToken ct) => QueryAsync("""
        SELECT DISTINCT ON (location_id, kind) id, location_id, source, kind, collected_at, data
        FROM readings
        WHERE location_id = ANY($1)
        ORDER BY location_id, kind, collected_at DESC
        """, [locationIds], ct);

    public Task<List<Reading>> GetHistoryAsync(string locationId, DateTime from, DateTime to, CancellationToken ct) => QueryAsync("""
        SELECT id, location_id, source, kind, collected_at, data
        FROM readings
        WHERE location_id = $1 AND collected_at BETWEEN $2 AND $3
        ORDER BY collected_at
        """, [locationId, from, to], ct);

    private async Task<List<Reading>> QueryAsync(string sql, object[] args, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand(sql);
        foreach (var arg in args)
        {
            cmd.Parameters.AddWithValue(arg);
        }

        var readings = new List<Reading>();
        await using var row = await cmd.ExecuteReaderAsync(ct);
        while (await row.ReadAsync(ct))
        {
            // Put the column values back into the JSON, then let the serializer
            // build the right Reading subclass from the "kind" field.
            var json = JsonNode.Parse(row.GetString(5))!.AsObject();
            json["id"] = row.GetGuid(0);
            json["locationId"] = row.GetString(1);
            json["source"] = row.GetString(2);
            json["kind"] = row.GetString(3);
            json["collectedAt"] = row.GetDateTime(4);
            readings.Add(json.Deserialize<Reading>(Json)!);
        }

        return readings;
    }
}
