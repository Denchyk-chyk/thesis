using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Services;
using BDFleVi.Application.Validation;
using BDFleVi.Application.Visualization;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BDFleVi.Tests.Services;

public sealed class VisualizationJobServiceTests
{
    [Fact]
    public async Task CreateAsync_StartsJobAndStreamReturnsProgressPointsAndCompletion()
    {
        var jobRepository = new FakeVisualizationJobRepository();
        var service = CreateService(new FakeDatasetRepository(), jobRepository);
        var request = new CreateVisualizationJobRequest(
            "dataset-1",
            new PreprocessingOptionsDto(
                NullHandlingMode.Drop,
                NormalizationMode.None,
                BinSize: 2,
                XAxisColumn: "day",
                YAxisColumn: "value",
                Filters: []));

        var created = await service.CreateAsync("owner-1", request, CancellationToken.None);

        var events = new List<VisualizationStreamEventDto>();
        await foreach (var streamEvent in service.StreamAsync(created.JobId, "owner-1", CancellationToken.None))
        {
            events.Add(streamEvent);
        }

        Assert.Equal("Queued", created.Status);
        Assert.Equal($"/api/visualizations/{created.JobId}/stream", created.StreamUrl);
        Assert.Contains(events, streamEvent => streamEvent.Type == "created");
        Assert.Contains(events, streamEvent => streamEvent.Type == "progress");
        Assert.Contains(events, streamEvent => streamEvent.Type == "point" && streamEvent.Point == new VisualizationPointDto("1", 15));
        Assert.Contains(events, streamEvent => streamEvent.Type == "completed" && streamEvent.Metadata?.RenderedPointCount == 2);

        var snapshot = await jobRepository.GetAsync(created.JobId, CancellationToken.None);
        Assert.NotNull(snapshot);
        Assert.Equal("Completed", snapshot.Status);
        Assert.Contains(jobRepository.StoredEvents, storedEvent => storedEvent.Event.Type == "point");

        var persistedStatus = await service.GetAsync(created.JobId, "owner-1", CancellationToken.None);
        Assert.Equal("Completed", persistedStatus.Status);
        Assert.Equal("Completed", persistedStatus.Stage);
    }

    [Fact]
    public async Task StreamAsync_ReplaysPersistedEventsToMultipleReaders()
    {
        var jobRepository = new FakeVisualizationJobRepository();
        var service = CreateService(new FakeDatasetRepository(), jobRepository);
        var request = new CreateVisualizationJobRequest(
            "dataset-1",
            new PreprocessingOptionsDto(
                NullHandlingMode.Drop,
                NormalizationMode.None,
                BinSize: 2,
                XAxisColumn: "day",
                YAxisColumn: "value",
                Filters: []));

        var created = await service.CreateAsync("owner-1", request, CancellationToken.None);
        _ = await ReadAllAsync(service.StreamAsync(created.JobId, "owner-1", CancellationToken.None));

        var firstReplay = await ReadAllAsync(service.StreamAsync(created.JobId, "owner-1", CancellationToken.None));
        var secondReplay = await ReadAllAsync(service.StreamAsync(created.JobId, "owner-1", CancellationToken.None));

        Assert.Equal(firstReplay.Select(streamEvent => streamEvent.Type), secondReplay.Select(streamEvent => streamEvent.Type));
        Assert.Equal(
            firstReplay.Where(streamEvent => streamEvent.Type == "point").Select(streamEvent => streamEvent.Point),
            secondReplay.Where(streamEvent => streamEvent.Type == "point").Select(streamEvent => streamEvent.Point));
    }

    [Fact]
    public async Task StreamAsync_StoresSafeErrorForUnexpectedJobFailure()
    {
        var jobRepository = new FakeVisualizationJobRepository();
        var service = CreateService(new FakeDatasetRepository(throwOnStream: true), jobRepository);
        var request = new CreateVisualizationJobRequest(
            "dataset-1",
            new PreprocessingOptionsDto(
                NullHandlingMode.Drop,
                NormalizationMode.None,
                BinSize: 1,
                XAxisColumn: "day",
                YAxisColumn: "value",
                Filters: []));

        var created = await service.CreateAsync("owner-1", request, CancellationToken.None);

        var events = await ReadAllAsync(service.StreamAsync(created.JobId, "owner-1", CancellationToken.None));

        var error = Assert.Single(events, streamEvent => streamEvent.Type == "error");
        Assert.Equal("Visualization job failed unexpectedly.", error.Error);

        var persistedStatus = await service.GetAsync(created.JobId, "owner-1", CancellationToken.None);
        Assert.Equal("Failed", persistedStatus.Status);
        Assert.Equal("Visualization job failed unexpectedly.", persistedStatus.Error);
    }

    [Fact]
    public async Task StreamAsync_MarksPersistedRunningJobAsFailedWhenNoWorkerIsActive()
    {
        var jobRepository = new FakeVisualizationJobRepository();
        var job = new VisualizationJobSnapshot(
            "job-1",
            "owner-1",
            "dataset-1",
            "Running",
            "StreamingPoints",
            65,
            10,
            100,
            null,
            DateTimeOffset.UtcNow,
            null);
        await jobRepository.AddAsync(job, CancellationToken.None);
        await jobRepository.AppendEventAsync(
            "job-1",
            1,
            new VisualizationStreamEventDto(
                "created",
                "job-1",
                "Queued",
                "Queued",
                0,
                0,
                100,
                null,
                null,
                null),
            CancellationToken.None);
        var service = CreateService(new FakeDatasetRepository(), jobRepository);

        var events = await ReadAllAsync(service.StreamAsync("job-1", "owner-1", CancellationToken.None));

        Assert.Contains(events, streamEvent => streamEvent.Type == "created");
        var error = Assert.Single(events, streamEvent => streamEvent.Type == "error");
        Assert.Equal("Visualization job was interrupted before completion.", error.Error);

        var snapshot = await jobRepository.GetAsync("job-1", CancellationToken.None);
        Assert.NotNull(snapshot);
        Assert.Equal("Failed", snapshot.Status);
        Assert.Equal("Interrupted", snapshot.Stage);
    }


    [Fact]
    public async Task CreateAsync_RejectsDatasetOwnedByAnotherUser()
    {
        var service = CreateService(new FakeDatasetRepository(), new FakeVisualizationJobRepository());
        var request = new CreateVisualizationJobRequest(
            "dataset-1",
            new PreprocessingOptionsDto(
                NullHandlingMode.Drop,
                NormalizationMode.None,
                BinSize: 1,
                XAxisColumn: "day",
                YAxisColumn: "value",
                Filters: []));

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            service.CreateAsync("owner-2", request, CancellationToken.None));

        Assert.Equal(ApiErrorCode.Forbidden, exception.Code);
    }

    private static PersistentVisualizationJobService CreateService(
        IDatasetRepository repository,
        IVisualizationJobRepository jobRepository)
    {
        var services = new ServiceCollection();
        services.AddSingleton(repository);
        services.AddSingleton(jobRepository);
        services.AddScoped<IDatasetValidator, DatasetValidator>();
        services.AddScoped<IVisualizationStreamProcessor, VisualizationStreamProcessor>();

        var provider = services.BuildServiceProvider();

        return new PersistentVisualizationJobService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PersistentVisualizationJobService>.Instance);
    }

    private static async Task<IReadOnlyCollection<VisualizationStreamEventDto>> ReadAllAsync(
        IAsyncEnumerable<VisualizationStreamEventDto> events)
    {
        var result = new List<VisualizationStreamEventDto>();
        await foreach (var streamEvent in events)
        {
            result.Add(streamEvent);
        }

        return result;
    }

    private sealed class FakeVisualizationJobRepository : IVisualizationJobRepository
    {
        private readonly Dictionary<string, VisualizationJobSnapshot> jobs = new(StringComparer.Ordinal);
        private readonly List<(string JobId, VisualizationJobStoredEvent StoredEvent)> events = [];

        public IReadOnlyCollection<VisualizationJobStoredEvent> StoredEvents =>
            events.Select(item => item.StoredEvent).ToArray();

        public Task AddAsync(VisualizationJobSnapshot job, CancellationToken cancellationToken)
        {
            jobs[job.Id] = job;
            return Task.CompletedTask;
        }

        public Task<VisualizationJobSnapshot?> GetAsync(string jobId, CancellationToken cancellationToken)
        {
            jobs.TryGetValue(jobId, out var job);
            return Task.FromResult(job);
        }

        public Task UpdateFromEventAsync(
            string jobId,
            VisualizationStreamEventDto streamEvent,
            CancellationToken cancellationToken)
        {
            if (!jobs.TryGetValue(jobId, out var job))
            {
                return Task.CompletedTask;
            }

            jobs[jobId] = job with
            {
                Status = streamEvent.Status,
                Stage = streamEvent.Stage,
                ProgressPercent = streamEvent.ProgressPercent,
                ProcessedRecords = streamEvent.ProcessedRecords,
                TotalRecords = streamEvent.TotalRecords,
                Error = streamEvent.Error,
                CompletedAt = streamEvent.Type is "completed" or "error" ? DateTimeOffset.UtcNow : job.CompletedAt
            };

            return Task.CompletedTask;
        }

        public Task AppendEventAsync(
            string jobId,
            long sequence,
            VisualizationStreamEventDto streamEvent,
            CancellationToken cancellationToken)
        {
            events.Add((jobId, new VisualizationJobStoredEvent(sequence, streamEvent)));
            return Task.CompletedTask;
        }

        public async IAsyncEnumerable<VisualizationJobStoredEvent> StreamEventsAsync(
            string jobId,
            long afterSequence,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var storedEvent in events
                .Where(item => item.JobId == jobId && item.StoredEvent.Sequence > afterSequence)
                .OrderBy(item => item.StoredEvent.Sequence)
                .Select(item => item.StoredEvent))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return storedEvent;
                await Task.Yield();
            }
        }
    }

    private sealed class FakeDatasetRepository : IDatasetRepository
    {
        private readonly bool throwOnStream;

        private readonly DatasetMetadata metadata = new(
            "dataset-1",
            "owner-1",
            "sample.csv",
            DatasetFileFormat.Csv,
            "dataset-1.csv",
            100,
            4,
            [
                new DatasetColumn("day", DatasetColumnType.Number, false),
                new DatasetColumn("value", DatasetColumnType.Number, false)
            ],
            DatasetProcessingStatus.Ready,
            DateTimeOffset.UtcNow);

        private readonly IReadOnlyCollection<DatasetRecord> records =
        [
            Record(1, 10),
            Record(2, 20),
            Record(3, 30),
            Record(4, 50)
        ];

        public FakeDatasetRepository(bool throwOnStream = false)
        {
            this.throwOnStream = throwOnStream;
        }

        public Task<DatasetMetadata?> GetMetadataAsync(string datasetId, CancellationToken cancellationToken)
        {
            return Task.FromResult<DatasetMetadata?>(datasetId == metadata.Id ? metadata : null);
        }

        public Task<IReadOnlyCollection<DatasetMetadata>> ListByOwnerAsync(
            string ownerId,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task AddMetadataAsync(DatasetMetadata metadata, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task UpdateStatusAsync(
            string datasetId,
            DatasetProcessingStatus status,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task AddRecordsAsync(
            string datasetId,
            IReadOnlyCollection<DatasetRecord> records,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyCollection<DatasetRecord>> GetRecordsAsync(
            string datasetId,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public async IAsyncEnumerable<DatasetRecord> StreamRecordsAsync(
            string datasetId,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (throwOnStream)
            {
                throw new InvalidOperationException("secret connection string leaked here");
            }

            foreach (var record in records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return record;
                await Task.Yield();
            }
        }

        public Task DeleteAsync(string datasetId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        private static DatasetRecord Record(double day, double value)
        {
            return new DatasetRecord(
                "dataset-1",
                new Dictionary<string, object?>
                {
                    ["day"] = day,
                    ["value"] = value
                });
        }
    }
}
