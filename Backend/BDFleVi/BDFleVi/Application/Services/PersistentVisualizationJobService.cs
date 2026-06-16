using System.Collections.Concurrent;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;
using BDFleVi.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BDFleVi.Application.Services;

public sealed class PersistentVisualizationJobService : IVisualizationJobService
{
    private static readonly TimeSpan StreamPollingInterval = TimeSpan.FromMilliseconds(250);

    private readonly ConcurrentDictionary<string, ActiveVisualizationJob> activeJobs = new(StringComparer.Ordinal);
    private readonly IServiceScopeFactory scopeFactory;
    private readonly ILogger<PersistentVisualizationJobService> logger;
    private readonly IOptions<VisualizationJobOptions> options;

    public PersistentVisualizationJobService(
        IServiceScopeFactory scopeFactory,
        ILogger<PersistentVisualizationJobService> logger,
        IOptions<VisualizationJobOptions> options)
    {
        this.scopeFactory = scopeFactory;
        this.logger = logger;
        this.options = options;
    }

    public async Task<VisualizationJobSnapshot> GetAsync(
        string jobId,
        string ownerId,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var snapshot = await jobRepository.GetAsync(jobId, cancellationToken);

        if (snapshot is null)
        {
            throw ApiException.NotFound("Visualization job was not found.");
        }

        if (!string.Equals(snapshot.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Visualization job belongs to another user.");
        }

        return snapshot;
    }

    public async Task<VisualizationJobCreatedDto> CreateAsync(
        string ownerId,
        CreateVisualizationJobRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw ApiException.Validation("Visualization job request body is required.");
        }

        if (string.IsNullOrWhiteSpace(request.DatasetId))
        {
            throw ApiException.Validation("Dataset id is required.");
        }

        if (request.Options is null)
        {
            throw ApiException.Validation("Visualization options are required.");
        }

        await using var validationScope = scopeFactory.CreateAsyncScope();
        var datasetRepository = validationScope.ServiceProvider.GetRequiredService<IDatasetRepository>();
        var jobRepository = validationScope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var validator = validationScope.ServiceProvider.GetRequiredService<IDatasetValidator>();
        await DeleteExpiredJobsAsync(jobRepository, cancellationToken);

        var activeJobCount = await jobRepository.CountActiveByOwnerAsync(ownerId, cancellationToken);
        var activeJobLimit = Math.Max(1, options.Value.MaxActiveJobsPerUser);
        if (activeJobCount >= activeJobLimit)
        {
            throw ApiException.Conflict(
                $"Active visualization job limit exceeded. Maximum active jobs per user is {activeJobLimit}.");
        }

        var metadata = await datasetRepository.GetMetadataAsync(request.DatasetId, cancellationToken);
        if (metadata is null)
        {
            throw ApiException.NotFound("Dataset was not found.");
        }

        if (!string.Equals(metadata.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Dataset belongs to another user.");
        }

        await validator.ValidatePreprocessingAsync(request.Options, metadata.Columns, cancellationToken);

        var jobId = Guid.NewGuid().ToString("N");
        var job = new VisualizationJobSnapshot(
            jobId,
            ownerId,
            request.DatasetId,
            VisualizationJobStatuses.Queued,
            VisualizationJobStages.Queued,
            0,
            0,
            metadata.RecordCount,
            null,
            DateTimeOffset.UtcNow,
            null);

        await jobRepository.AddAsync(job, cancellationToken);

        var activeJob = new ActiveVisualizationJob(jobId, ownerId, request.DatasetId);

        if (!activeJobs.TryAdd(jobId, activeJob))
        {
            throw new InvalidOperationException("Could not create visualization job.");
        }

        await PersistAndPublishAsync(
            jobRepository,
            activeJob,
            new VisualizationStreamEventDto(
                VisualizationStreamEventTypes.Created,
                jobId,
                VisualizationJobStatuses.Queued,
                VisualizationJobStages.Queued,
                0,
                0,
                metadata.RecordCount,
                null,
                null,
                null),
            cancellationToken);

        // The HTTP request should return immediately with a stream URL. Actual
        // processing continues in the background and persists every event so the
        // frontend can reconnect or replay a finished job later.
        _ = Task.Run(() => RunJobAsync(activeJob, request), CancellationToken.None);

        return new VisualizationJobCreatedDto(
            jobId,
            VisualizationJobStatuses.Queued,
            $"/api/v1/visualizations/{jobId}/stream");
    }

    public async Task<VisualizationJobSnapshot> CancelAsync(
        string jobId,
        string ownerId,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var snapshot = await jobRepository.GetAsync(jobId, cancellationToken);

        if (snapshot is null)
        {
            throw ApiException.NotFound("Visualization job was not found.");
        }

        if (!string.Equals(snapshot.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Visualization job belongs to another user.");
        }

        if (IsTerminal(snapshot.Status))
        {
            return snapshot;
        }

        var canceledEvent = new VisualizationStreamEventDto(
            VisualizationStreamEventTypes.Canceled,
            jobId,
            VisualizationJobStatuses.Canceled,
            VisualizationJobStages.Canceled,
            snapshot.ProgressPercent,
            snapshot.ProcessedRecords,
            snapshot.TotalRecords,
            null,
            null,
            null);

        if (activeJobs.TryGetValue(jobId, out var activeJob))
        {
            activeJob.Cancel();
            await PersistAndPublishAsync(jobRepository, activeJob, canceledEvent, cancellationToken);
        }
        else
        {
            var sequence = await jobRepository.GetLastSequenceAsync(jobId, cancellationToken) + 1;
            await jobRepository.AppendEventAsync(jobId, sequence, canceledEvent, cancellationToken);
            await jobRepository.UpdateFromEventAsync(jobId, canceledEvent, cancellationToken);
        }

        var canceledSnapshot = await jobRepository.GetAsync(jobId, cancellationToken);
        return canceledSnapshot ?? snapshot with
        {
            Status = VisualizationJobStatuses.Canceled,
            Stage = VisualizationJobStages.Canceled,
            CompletedAt = DateTimeOffset.UtcNow
        };
    }

    public async IAsyncEnumerable<VisualizationStreamEventDto> StreamAsync(
        string jobId,
        string ownerId,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var snapshot = await jobRepository.GetAsync(jobId, cancellationToken);

        if (snapshot is null)
        {
            throw ApiException.NotFound("Visualization job was not found.");
        }

        if (!string.Equals(snapshot.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Visualization job belongs to another user.");
        }

        if (IsTerminal(snapshot.Status))
        {
            // Terminal jobs are fully persisted, so the stream endpoint simply
            // replays stored events instead of waiting for an in-memory worker.
            await foreach (var storedEvent in jobRepository.StreamEventsAsync(jobId, 0, cancellationToken))
            {
                yield return storedEvent.Event;
            }

            yield break;
        }

        var lastSequence = 0L;
        while (true)
        {
            // Live streaming is implemented as persisted-event polling. This keeps
            // the API resilient to multiple clients and preserves a replayable log.
            await foreach (var storedEvent in jobRepository.StreamEventsAsync(jobId, lastSequence, cancellationToken))
            {
                lastSequence = storedEvent.Sequence;
                yield return storedEvent.Event;
            }

            snapshot = await jobRepository.GetAsync(jobId, cancellationToken);
            if (snapshot is null || IsTerminal(snapshot.Status))
            {
                await foreach (var storedEvent in jobRepository.StreamEventsAsync(jobId, lastSequence, cancellationToken))
                {
                    lastSequence = storedEvent.Sequence;
                    yield return storedEvent.Event;
                }

                yield break;
            }

            if (!activeJobs.ContainsKey(jobId))
            {
                var interruptedEvent = new VisualizationStreamEventDto(
                    VisualizationStreamEventTypes.Error,
                    jobId,
                    VisualizationJobStatuses.Failed,
                    VisualizationJobStages.Interrupted,
                    snapshot.ProgressPercent,
                    snapshot.ProcessedRecords,
                    snapshot.TotalRecords,
                    null,
                    null,
                    "Visualization job was interrupted before completion.");
                lastSequence++;
                await jobRepository.AppendEventAsync(jobId, lastSequence, interruptedEvent, cancellationToken);
                await jobRepository.UpdateFromEventAsync(jobId, interruptedEvent, cancellationToken);
                yield return interruptedEvent;
                yield break;
            }

            await Task.Delay(StreamPollingInterval, cancellationToken);
        }
    }

    private async Task RunJobAsync(
        ActiveVisualizationJob activeJob,
        CreateVisualizationJobRequest request)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var datasetRepository = scope.ServiceProvider.GetRequiredService<IDatasetRepository>();
            var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
            var streamProcessor = scope.ServiceProvider.GetRequiredService<IVisualizationStreamProcessor>();

            var metadata = await datasetRepository.GetMetadataAsync(request.DatasetId, activeJob.CancellationToken);
            if (metadata is null)
            {
                throw ApiException.NotFound("Dataset was not found.");
            }

            await foreach (var streamEvent in streamProcessor.StreamAsync(
                activeJob.JobId,
                request.DatasetId,
                metadata.RecordCount,
                token => datasetRepository.StreamRecordsAsync(request.DatasetId, token),
                request.Options,
                activeJob.CancellationToken))
            {
                if (activeJob.IsCancellationRequested)
                {
                    break;
                }

                await PersistAndPublishAsync(jobRepository, activeJob, streamEvent, activeJob.CancellationToken);
            }
        }
        catch (OperationCanceledException) when (activeJob.IsCancellationRequested)
        {
            logger.LogInformation("Visualization job {JobId} was canceled.", activeJob.JobId);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Visualization job {JobId} failed.", activeJob.JobId);

            await using var scope = scopeFactory.CreateAsyncScope();
            var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();

            await PersistAndPublishAsync(
                jobRepository,
                activeJob,
                new VisualizationStreamEventDto(
                    VisualizationStreamEventTypes.Error,
                    activeJob.JobId,
                    VisualizationJobStatuses.Failed,
                    VisualizationJobStages.Failed,
                    null,
                    0,
                    null,
                    null,
                    null,
                    GetSafeErrorMessage(exception)),
                CancellationToken.None);
        }
        finally
        {
            activeJobs.TryRemove(activeJob.JobId, out _);
        }
    }

    private static async Task PersistAndPublishAsync(
        IVisualizationJobRepository jobRepository,
        ActiveVisualizationJob activeJob,
        VisualizationStreamEventDto streamEvent,
        CancellationToken cancellationToken)
    {
        var sequence = activeJob.NextSequence();
        await jobRepository.AppendEventAsync(activeJob.JobId, sequence, streamEvent, cancellationToken);
        await jobRepository.UpdateFromEventAsync(activeJob.JobId, streamEvent, cancellationToken);
    }

    private static bool IsTerminal(string status)
    {
        return string.Equals(status, VisualizationJobStatuses.Completed, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, VisualizationJobStatuses.Failed, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, VisualizationJobStatuses.Canceled, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetSafeErrorMessage(Exception exception)
    {
        return exception is ApiException ? exception.Message : "Visualization job failed unexpectedly.";
    }

    private async Task DeleteExpiredJobsAsync(
        IVisualizationJobRepository jobRepository,
        CancellationToken cancellationToken)
    {
        if (options.Value.RetentionDays <= 0)
        {
            return;
        }

        var cutoff = DateTimeOffset.UtcNow.AddDays(-options.Value.RetentionDays);
        await jobRepository.DeleteTerminalJobsOlderThanAsync(
            cutoff,
            Math.Max(1, options.Value.CleanupBatchSize),
            cancellationToken);
    }

    private sealed class ActiveVisualizationJob
    {
        private readonly CancellationTokenSource cancellationTokenSource = new();
        private long sequence;

        public ActiveVisualizationJob(
            string jobId,
            string ownerId,
            string datasetId)
        {
            JobId = jobId;
            OwnerId = ownerId;
            DatasetId = datasetId;
        }

        public string JobId { get; }

        public string OwnerId { get; }

        public string DatasetId { get; }

        public CancellationToken CancellationToken => cancellationTokenSource.Token;

        public bool IsCancellationRequested => cancellationTokenSource.IsCancellationRequested;

        public void Cancel()
        {
            cancellationTokenSource.Cancel();
        }

        public long NextSequence()
        {
            return Interlocked.Increment(ref sequence);
        }
    }
}
