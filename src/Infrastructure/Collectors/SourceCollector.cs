using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NinerMonitor.Application;
using NinerMonitor.Domain;

namespace NinerMonitor.Infrastructure.Collectors;

/// <summary>
/// Base class for the background jobs that collect readings from campus sources.
/// ASP.NET Core starts each one when the app starts and stops it on shutdown.
/// </summary>
public abstract class SourceCollector(ReadingIngestionService ingestion, ILogger logger) : BackgroundService
{
    protected static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    protected ILogger Logger => logger;

    /// <summary>
    /// Runs <see cref="CollectAsync"/> until shutdown.
    /// Restarts it 10 seconds after it fails or returns.
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await CollectAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "{Collector} failed; retrying in {Delay}.", GetType().Name, RetryDelay);
            }

            await Task.Delay(RetryDelay, ct);
        }
    }

    protected abstract Task CollectAsync(CancellationToken ct);

    protected Task IngestAsync(Reading reading, CancellationToken ct) => ingestion.IngestAsync(reading, ct);
}
