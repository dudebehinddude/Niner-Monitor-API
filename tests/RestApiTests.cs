using System.Net;
using System.Text.Json;

namespace NinerMonitor.Tests;

[Collection("api")]
public sealed class RestApiTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.App.CreateClient();

    [Fact]
    public async Task Locations_lists_every_configured_location()
    {
        var locations = await GetJsonAsync("/api/locations");

        Assert.Equal(13, locations.GetArrayLength());
        Assert.Contains(locations.EnumerateArray(), l => l.GetProperty("id").GetString() == "sovi");
    }

    [Fact]
    public async Task Current_returns_the_newest_reading()
    {
        await fixture.IngestAsync(ApiFixture.Occupancy("social-704", 40));
        await fixture.IngestAsync(ApiFixture.Occupancy("social-704", 41));

        var readings = await GetJsonAsync("/api/readings/current?locations=social-704");

        var reading = Assert.Single(readings.EnumerateArray());
        Assert.Equal(41, reading.GetProperty("occupancy").GetInt32());
    }

    [Fact]
    public async Task History_returns_readings_in_the_time_range()
    {
        await fixture.IngestAsync(ApiFixture.Occupancy("atkins-library", 100));
        await fixture.IngestAsync(ApiFixture.Occupancy("atkins-library", 101));
        var from = DateTime.UtcNow.AddHours(-1).ToString("O");
        var to = DateTime.UtcNow.AddHours(1).ToString("O");

        var readings = await GetJsonAsync($"/api/readings/history?location=atkins-library&from={from}&to={to}");

        Assert.Equal([100, 101], readings.EnumerateArray().Select(r => r.GetProperty("occupancy").GetInt32()));
    }

    [Fact]
    public async Task Any_website_can_call_the_api()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/locations");
        request.Headers.Add("Origin", "https://example.com");

        var response = await _client.SendAsync(request);

        Assert.Equal("*", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Theory]
    [InlineData("/api/readings/current?locations=not-a-place")]
    [InlineData("/api/readings/history?location=sovi")] // missing from and to
    [InlineData("/api/readings/history?location=sovi&from=2026-12-02&to=2026-12-01")] // from is after to
    public async Task Bad_requests_return_400(string url)
    {
        var response = await _client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<JsonElement> GetJsonAsync(string url)
    {
        var response = await _client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }
}
