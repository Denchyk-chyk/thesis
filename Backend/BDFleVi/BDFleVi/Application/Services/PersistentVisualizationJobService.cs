using System.Collections.Concurrent;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BDFleVi.Application.Services;

public sealed class PersistentVisualizationJobService : IVisualizationJobService
{
    private static readonly TimeSpan StreamPollingInterval = TimeSpan.FromMilliseconds(250);

    private readonly ConcurrentDictionary<string, ActiveVisualizationJob> activeJobs = new(StringComparer.Ordinal);
    private readonly IServiceScopeFactory scopeFactory;
    private readonly ILogger<PersistentVisualizationJobService> logger;

    public PersistentVisualizationJobService(
        IServiceScopeFactory scopeFactory,
        ILogger<PersistentVisualizationJobService> logger)
    {
        this.scopeFactory = scopeFactory;
        this.logger = logger;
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
            "Queued",
            "Queued",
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
                "created",
                jobId,
                "Queued",
                "Queued",
                0,
                0,
                metadata.RecordCount,
                null,
                null,
                null),
            cancellationToken);

        _ = Task.Run(() => RunJobAsync(activeJob, request, CancellationToken.None), CancellationToken.None);

        return new VisualizationJobCreatedDto(
            jobId,
            "Queued",
            $"/api/visualizations/{jobId}/stream");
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
            await foreach (var storedEvent in jobRepository.StreamEventsAsync(jobId, 0, cancellationToken))
            {
                yield return storedEvent.Event;
            }

            yield break;
        }

        var lastSequence = 0L;
        while (true)
        {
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
                    "error",
                    jobId,
                    "Failed",
                    "Interrupted",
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
        CreateVisualizationJobRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var datasetRepository = scope.ServiceProvider.GetRequiredService<IDatasetRepository>();
            var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
            var streamProcessor = scope.ServiceProvider.GetRequiredService<IVisualizationStreamProcessor>();

            var metadata = await datasetRepository.GetMetadataAsync(request.DatasetId, cancellationToken);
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
                cancellationToken))
            {
                await PersistAndPublishAsync(jobRepository, activeJob, streamEvent, cancellationToken);
            }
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
                    "error",
                    activeJob.JobId,
                    "Failed",
                    "Failed",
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
        return string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "Failed", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetSafeErrorMessage(Exception exception)
    {
        return exception is ApiException ? exception.Message : "Visualization job failed unexpectedly.";
    }

    private sealed class ActiveVisualizationJob
    {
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

        public long NextSequence()
        {
            return Interlocked.Increment(ref sequence);
        }
    }
}
