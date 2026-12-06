using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using NinerMonitor.Application;

namespace NinerMonitor.Api.Controllers;

/// <summary>Serves locations and readings over REST.</summary>
[ApiController]
[Route("api")]
public sealed class ReadingController(ReadingQueryService queries) : ControllerBase
{
    /// <summary>
    /// Lists every tracked location.
    /// GET /api/locations
    /// </summary>
    [HttpGet("locations")]
    public IActionResult GetLocations() => Ok(queries.Locations);

    /// <summary>
    /// Returns the newest readings, for every location unless some are given.
    /// GET /api/readings/current?locations=sovi,north-deck
    /// </summary>
    [HttpGet("readings/current")]
    public async Task<IActionResult> GetCurrent(string? locations, CancellationToken ct)
    {
        var ids = (locations ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        try
        {
            return Ok(await queries.GetCurrentAsync(ids, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Returns one location's readings between two times.
    /// GET /api/readings/history?location=sovi&amp;from=2026-12-01T00:00:00Z&amp;to=2026-12-02T00:00:00Z
    /// </summary>
    [HttpGet("readings/history")]
    public async Task<IActionResult> GetHistory(
        [BindRequired] string location,
        [BindRequired] DateTimeOffset from,
        [BindRequired] DateTimeOffset to,
        CancellationToken ct)
    {
        try
        {
            return Ok(await queries.GetHistoryAsync(location, from.UtcDateTime, to.UtcDateTime, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
