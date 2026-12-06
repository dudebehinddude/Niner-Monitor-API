# Niner Monitor API

Collects live UNC Charlotte parking, Atkins Library, and dining hall data, stores it in PostgreSQL, and serves it over REST and WebSockets.

## Running

### With Docker (no Swagger)

Requires Docker.

```bash
docker compose up --build
```

The API runs at `http://localhost:8080` and starts its own PostgreSQL container.

To use an existing PostgreSQL server instead, set `DATABASE_URL` in `.env` (see `.env.example`). The local database container is then skipped, and the API joins the `database` Docker network.

```
DATABASE_URL=postgres://user:password@host:5432/niner_monitor
```

### With `dotnet run` (with Swagger)

Requires Docker and the .NET 10 SDK.

```bash
docker compose up -d local-db
dotnet run --project src
```

The API runs at `http://localhost:5281`, with Swagger at `http://localhost:5281/swagger`.

### Tests

```bash
dotnet test
```

Docker must be running. The tests start their own temporary database.

## REST API

| Endpoint | Returns |
| --- | --- |
| `GET /api/locations` | Every tracked location |
| `GET /api/readings/current?locations=a,b` | Newest reading of each kind per location (all locations if `locations` is left out) |
| `GET /api/readings/history?location=a&from=...&to=...` | One location's readings between two times, oldest first |

Location ids (as of 12/5/26): `cone-deck-fs`, `cone-deck-vs`, `cri-deck`, `east-deck-1`, `east-deck-2-3`, `north-deck`, `south-village-deck`, `union-deck-lower`, `union-deck-upper`, `west-deck`, `atkins-library`, `sovi`, `social-704`.

```bash
curl http://localhost:8080/api/locations
curl "http://localhost:8080/api/readings/current?locations=sovi,north-deck"
curl "http://localhost:8080/api/readings/history?location=sovi&from=2026-12-01T00:00:00Z&to=2026-12-02T00:00:00Z"
```

Unknown locations, missing parameters, or `from` after `to` return `400`:

```json
{"error": "Unknown location(s): nope"}
```

### Readings

Every reading has `kind`, `id`, `locationId`, `source`, and `collectedAt` (UTC). The other fields depend on `kind`:

```json
{"kind": "parking", "percentAvailable": 0.42, "locationId": "north-deck", ...}
{"kind": "occupancy", "occupancy": 175, "capacity": 896, "isOpen": null, "locationId": "sovi", ...}
{"kind": "library_hours", "serviceDate": "2026-12-05", "opensAt": "2026-12-05T12:00:00Z", "closesAt": "2026-12-06T07:00:00Z", "isClosed": false, "locationId": "atkins-library", ...}
```

`percentAvailable` runs from `0` (full) to `1` (empty).

## WebSocket API

Connect to `ws://localhost:8080/ws/readings`, then send JSON messages.

| Client message | Server response |
| --- | --- |
| `{"action": "subscribe", "locations": ["sovi"]}` | `{"type": "snapshot", "readings": [...]}`, then `{"type": "reading", "reading": {...}}` each time a new reading is saved |
| `{"action": "unsubscribe", "locations": ["sovi"]}` | `{"type": "unsubscribed", "locations": ["sovi"]}` |
| Anything invalid | `{"type": "error", "error": "..."}` |

Example from a browser console:

```js
const ws = new WebSocket("ws://localhost:8080/ws/readings");

ws.onopen = () => {
  const message = {
    action: "subscribe",
    locations: ["sovi", "north-deck"],
  };
  ws.send(JSON.stringify(message));
};

ws.onmessage = (event) => {
  const message = JSON.parse(event.data);
  console.log(message.type, message);
};
```
