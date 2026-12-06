using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NinerMonitor.Application;
using NinerMonitor.Domain;
using NinerMonitor.Infrastructure.Collectors;
using Testcontainers.PostgreSql;

namespace NinerMonitor.Tests;

/// <summary>
/// Runs the app in memory against a temporary PostgreSQL container (requires Docker).
/// The collectors are removed, so tests add their own readings with <see cref="IngestAsync"/>.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();

    public WebApplicationFactory<Program> App { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        Environment.SetEnvironmentVariable("DATABASE_URL",
            $"postgres://postgres:postgres@{_postgres.Hostname}:{_postgres.GetMappedPublicPort(5432)}/postgres");

        App = new WebApplicationFactory<Program>().WithWebHostBuilder(web => web.ConfigureServices(services =>
        {
            foreach (var collector in services.Where(s => s.ImplementationType?.IsSubclassOf(typeof(SourceCollector)) == true).ToList())
            {
                services.Remove(collector);
            }
        }));
    }

    /// <summary>
    /// Ingests a reading through the same path the collectors use: validate, save, then publish.
    /// </summary>
    public Task IngestAsync(Reading reading) =>
        App.Services.GetRequiredService<ReadingIngestionService>().IngestAsync(reading, CancellationToken.None);

    public static OccupancyReading Occupancy(string locationId, int occupancy) =>
        new() { LocationId = locationId, Source = "test", Occupancy = occupancy };

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

/// <summary>Shares one ApiFixture across test classes and runs them one at a time.</summary>
[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;
