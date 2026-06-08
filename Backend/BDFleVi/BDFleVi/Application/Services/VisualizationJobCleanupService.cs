using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BDFleVi.Application.Services;

public sealed class VisualizationJobCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory scopeFactory;
    private readonly ILogger<VisualizationJobCleanupService> logger;
    private readonly IOptions<VisualizationJobOptions> options;

    public VisualizationJobCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<VisualizationJobCleanupService> logger,
        IOptions<VisualizationJobOptions> options)
    {
        this.scopeFactory = scopeFactory;
        this.logger = logger;
        this.options = options;
    }

    public async Task<long> CleanupOnceAsync(CancellationToken cancellationToken)
    {
        var retentionDays = options.Value.RetentionDays;
        if (retentionDays <= 0)
        {
            logger.LogInformation("Visualization job cleanup is disabled because RetentionDays is {RetentionDays}.", retentionDays);
            return 0;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-retentionDays);
        var deletedCount = await repository.DeleteTerminalJobsOlderThanAsync(
            cutoff,
            Math.Max(1, options.Value.CleanupBatchSize),
            cancellationToken);

        if (deletedCount > 0)
        {
            logger.LogInformation("Deleted {DeletedCount} expired visualization jobs and their events.", deletedCount);
        }

        return deletedCount;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.RetentionDays <= 0)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Visualization job cleanup failed.");
            }

            await Task.Delay(GetCleanupInterval(), stoppingToken);
        }
    }

    private TimeSpan GetCleanupInterval()
    {
        return TimeSpan.FromMinutes(Math.Max(1, options.Value.CleanupIntervalMinutes));
    }
}
