using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace NinerMonitor.Tests;

[Collection("api")]
public sealed class WebSocketTests(ApiFixture fixture)
{
    [Fact]
    public async Task Subscribe_sends_a_snapshot_then_live_readings()
    {
        await fixture.IngestAsync(ApiFixture.Occupancy("sovi", 10));
        using var socket = await ConnectAsync();

        await SendAsync(socket, """{"action": "subscribe", "locations": ["sovi"]}""");
        var snapshot = await ReceiveAsync(socket);
        await fixture.IngestAsync(ApiFixture.Occupancy("sovi", 20));
        var live = await ReceiveAsync(socket);

        Assert.Equal("snapshot", snapshot.GetProperty("type").GetString());
        var current = Assert.Single(snapshot.GetProperty("readings").EnumerateArray());
        Assert.Equal(10, current.GetProperty("occupancy").GetInt32());
        Assert.Equal("reading", live.GetProperty("type").GetString());
        Assert.Equal("sovi", live.GetProperty("reading").GetProperty("locationId").GetString());
        Assert.Equal(20, live.GetProperty("reading").GetProperty("occupancy").GetInt32());
    }

    [Fact]
    public async Task Only_subscribed_locations_are_sent()
    {
        using var socket = await ConnectAsync();
        await SendAsync(socket, """{"action": "subscribe", "locations": ["sovi"]}""");
        await ReceiveAsync(socket); // snapshot

        await fixture.IngestAsync(ApiFixture.Occupancy("social-704", 5)); // not subscribed
        await fixture.IngestAsync(ApiFixture.Occupancy("sovi", 30));

        // If the social-704 reading had been sent, it would arrive first.
        var live = await ReceiveAsync(socket);
        Assert.Equal("sovi", live.GetProperty("reading").GetProperty("locationId").GetString());
    }

    [Fact]
    public async Task Unsubscribe_stops_live_readings()
    {
        using var socket = await ConnectAsync();
        await SendAsync(socket, """{"action": "subscribe", "locations": ["sovi"]}""");
        await ReceiveAsync(socket); // snapshot

        await SendAsync(socket, """{"action": "unsubscribe", "locations": ["sovi"]}""");
        var unsubscribed = await ReceiveAsync(socket);
        await fixture.IngestAsync(ApiFixture.Occupancy("sovi", 50));
        await SendAsync(socket, "not json");

        // If the sovi reading had been sent, it would arrive before this error.
        Assert.Equal("unsubscribed", unsubscribed.GetProperty("type").GetString());
        Assert.Equal("error", (await ReceiveAsync(socket)).GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"action": "dance", "locations": ["sovi"]}""")]
    [InlineData("""{"action": "subscribe", "locations": ["not-a-place"]}""")]
    public async Task Bad_messages_get_an_error_reply(string message)
    {
        using var socket = await ConnectAsync();

        await SendAsync(socket, message);

        Assert.Equal("error", (await ReceiveAsync(socket)).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Plain_http_request_returns_400()
    {
        var response = await fixture.App.CreateClient().GetAsync("/ws/readings");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private Task<WebSocket> ConnectAsync() =>
        fixture.App.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/ws/readings"), CancellationToken.None);

    private static Task SendAsync(WebSocket socket, string text) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);

    /// <summary>Waits up to 5 seconds for the next message and parses it as JSON.</summary>
    private static async Task<JsonElement> ReceiveAsync(WebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var buffer = new byte[64 * 1024];
        var result = await socket.ReceiveAsync(buffer, timeout.Token);
        return JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, result.Count)).RootElement;
    }
}
